using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Paperless.Application.Abstractions;
using Paperless.Application.Exceptions;
using Paperless.Infrastructure.Persistence;

namespace Paperless.Infrastructure.Storage;

/// <summary>Entfernt ungenutzte Uploads und ersetzte Originale. Eine gespeicherte Dokumentreferenz schützt die Datei auch bei unklarem Ausgang eines früheren Vorgangs.</summary>
public sealed class FileCleanupWorker(
    IDbContextFactory<PaperlessDbContext> contextFactory,
    IFileStorage storage,
    IOptions<MinioStorageOptions> options,
    ILogger<FileCleanupWorker> logger) : BackgroundService
{
    /// <summary>25 Dateien je Runde begrenzen die Arbeit im Hintergrund; ein kleiner Startwert schützt normale API-Anfragen vor langer Konkurrenz.</summary>
    private const int MaxCleanupJobsPerCycle = 25;
    /// <summary>Nach einer Stunde wird spätestens erneut versucht, alte Dateien zu entfernen.</summary>
    private const int MaxRetryDelaySeconds = 3600;
    /// <summary>30 Sekunden Grundabstand lassen kurze Ausfälle abklingen; mit dem ersten Fehler steigt der Abstand auf eine Minute.</summary>
    private const int InitialRetryDelaySeconds = 30;
    /// <summary>Ab Exponent 7 wären es 3.840 Sekunden und damit bereits mehr als die maximale Stunde; weiteres Wachstum ist unnötig.</summary>
    private const int MaxRetryExponent = 7;
    /// <summary>Der reine Anzeigezähler wird bei 1.000 gedeckelt, damit er nicht unbegrenzt wächst. Bereinigung wird trotzdem weiter versucht.</summary>
    private const int MaxDisplayedAttempts = 1000;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.CleanupEnabled)
        {
            logger.LogInformation("Dateibereinigung ist deaktiviert; vorgemerkte Aufträge bleiben erhalten.");
            return;
        }
        logger.LogInformation("Dateibereinigung gestartet; höchstens {BatchSize} Dateien je Runde.", MaxCleanupJobsPerCycle);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.Value.CleanupIntervalSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    for (var count = 0; count < MaxCleanupJobsPerCycle && await ProcessNextAsync(stoppingToken); count++) { }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    logger.LogError("Dateibereinigung konnte nicht abgeschlossen werden ({FailureType}); gespeicherte Aufträge werden später erneut versucht.", exception.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        logger.LogInformation("Dateibereinigung beendet.");
    }

    /// <summary>Reserviert einen Bereinigungsauftrag und prüft nochmals die Dokumentreferenzen. Bei Speicherausfall bleibt der Auftrag mit späterem Ausführungszeitpunkt erhalten.</summary>
    public async Task<bool> ProcessNextAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        // Dieselbe Reservierungszeile schützt auch die Aktivierung eines Uploads gegen gleichzeitige Bereinigung.
        var jobs = await context.FileCleanupJobs.FromSqlInterpolated($"""
            SELECT * FROM public."FileCleanupJobs" WHERE "NotBefore" <= {DateTime.UtcNow}
            ORDER BY "NotBefore", "ObjectKey" LIMIT 1 FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);
        if (jobs.Count == 0)
            return false;
        var job = jobs[0];
        if (await context.Documents.AnyAsync(document => document.StorageKey == job.ObjectKey, cancellationToken))
        {
            // Eine gespeicherte Dokumentreferenz schützt die Datei auch dann, wenn ein früherer Aufrufer den Commit nicht sicher bestätigen konnte.
            logger.LogDebug("Bereinigung für {ObjectKey} aufgehoben: Ein Dokument verwendet die Datei noch.", job.ObjectKey);
            context.FileCleanupJobs.Remove(job);
        }
        else
        {
            try
            {
                // Die Sperre bleibt bis zum Löschen bestehen: Ein gleichzeitig fertig werdender Upload darf diese Datei nicht mehr aktivieren.
                await storage.DeleteAsync(job.ObjectKey, cancellationToken);
                context.FileCleanupJobs.Remove(job);
            }
            catch (Exception exception) when (exception is FileStorageUnavailableException or FileStorageIntegrityException)
            {
                job.Attempts = Math.Min(job.Attempts + 1, MaxDisplayedAttempts);
                job.NotBefore = DateTime.UtcNow.AddSeconds(Math.Min(MaxRetryDelaySeconds, InitialRetryDelaySeconds * Math.Pow(2, Math.Min(job.Attempts, MaxRetryExponent))));
                logger.LogWarning("Bereinigung für {ObjectKey} nach Versuch {Attempt} verschoben.", job.ObjectKey, job.Attempts);
            }
        }
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
