using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Paperless.Application.Abstractions;
using Paperless.Application.Exceptions;
using Paperless.Application.Services;
using Paperless.Application.Storage;
using Paperless.Infrastructure.Persistence;

namespace Paperless.Infrastructure.Storage;

/// <summary>Führt ausdrückliche Wartungsbefehle für alte Datenbankdateien aus. Erst kopieren und prüfen, erst auf separaten Wunsch die alte Kopie entfernen.</summary>
public sealed class FileMigrationService(
    PaperlessDbContext context,
    IDocumentRepository repository,
    IFileStorage storage,
    FileCleanupWorker cleanup,
    ILogger<FileMigrationService> logger)
{
    /// <summary>50 IDs pro Lesevorgang halten die Arbeitsliste klein. Die großen Originaldateien werden weiterhin einzeln verarbeitet.</summary>
    private const int DocumentBatchSize = 50;
    /// <summary>100 Aufträge begrenzen den manuellen Bereinigungslauf, damit der Konsolenbefehl endet; weitere Aufträge bleiben für den Hintergrunddienst bestehen.</summary>
    private const int MaxManualCleanupJobs = 100;

    /// <summary>Verarbeitet Dateien in kleinen Paketen und fährt nach Einzelfehlern fort. Die alte Datenbankkopie bleibt bis zum gesonderten purge-Befehl bestehen.</summary>
    public async Task<int> RunAsync(string operation, CancellationToken cancellationToken)
    {
        logger.LogInformation("Datei-Wartungsbefehl {Operation} gestartet.", operation);
        if (operation == "status")
        {
            await LogStatusAsync(cancellationToken);
            return 0;
        }
        if (operation == "cleanup")
        {
            for (var count = 0; count < MaxManualCleanupJobs && await cleanup.ProcessNextAsync(cancellationToken); count++) { }
            await LogStatusAsync(cancellationToken);
            return 0;
        }
        if (operation is not ("migrate" or "verify" or "purge"))
            throw new ArgumentException("Use files status, migrate, verify, purge or cleanup.", nameof(operation));

        var processed = 0;
        var failures = 0;
        var lastId = 0;
        while (true)
        {
            var query = context.Documents.AsNoTracking().Where(document => document.Id > lastId);
            query = operation == "migrate"
                ? query.Where(document => document.StorageKey == null && document.FileContent != null)
                : query.Where(document => document.StorageKey != null);
            if (operation == "purge")
                query = query.Where(document => document.FileContent != null);
            var ids = await query.OrderBy(document => document.Id).Select(document => document.Id).Take(DocumentBatchSize).ToListAsync(cancellationToken);
            if (ids.Count == 0)
                break;
            foreach (var id in ids)
            {
                lastId = id;
                try
                {
                    var document = await context.Documents.SingleOrDefaultAsync(document => document.Id == id, cancellationToken);
                    if (document is null)
                        continue;
                    if (operation == "migrate")
                    {
                        if (document.StorageKey is not null || document.FileContent is not { Length: > 0 } source)
                            continue;
                        if (source.LongLength > DocumentService.MaxDocumentSizeBytes)
                            throw new FileStorageIntegrityException("Legacy original exceeds the supported 25 MiB limit; its database copy is retained.");
                        var sha256 = FileIntegrity.Sha256(source);
                        var key = await repository.BeginFileUploadAsync(cancellationToken);
                        await storage.WriteAsync(key, source, document.ContentType, cancellationToken);
                        var stored = await storage.ReadAsync(key, cancellationToken);
                        FileIntegrity.Verify(stored, sha256, source.LongLength);
                        document.StorageKey = key;
                        document.FileSha256 = sha256;
                        document.FileSizeBytes = source.LongLength;
                        // Die alte Kopie bleibt, bis der separate purge-Befehl beide Kopien nochmals geprüft hat.
                        await repository.SaveFileChangesAsync(key, null, cancellationToken);
                    }
                    else
                    {
                        if (document.StorageKey is null)
                            continue;
                        var stored = await storage.ReadAsync(document.StorageKey, cancellationToken);
                        FileIntegrity.Verify(stored, document.FileSha256, document.FileSizeBytes);
                        if (document.FileContent is { Length: > 0 } source)
                            FileIntegrity.Verify(source, document.FileSha256, document.FileSizeBytes);
                        if (operation == "purge")
                        {
                            document.FileContent = null;
                            await context.SaveChangesAsync(cancellationToken);
                        }
                    }
                    processed++;
                    logger.LogInformation("Datei-Wartung {Operation} für Dokument {DocumentId} abgeschlossen.", operation, id);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    failures++;
                    logger.LogError("Datei-Wartung {Operation} für Dokument {DocumentId} fehlgeschlagen: {FailureType}.",
                        operation, id, exception.GetType().Name);
                }
                finally
                {
                    context.ChangeTracker.Clear();
                }
            }
        }
        if (operation == "purge" && await context.Documents.AnyAsync(
            document => document.FileContent != null && document.FileContent.Length > 0, cancellationToken))
        {
            failures++;
            logger.LogWarning("Alte Datenbank-Originale verbleiben. Vor erneutem Entfernen erst erfolgreich übertragen und prüfen.");
        }
        logger.LogInformation("Datei-Wartung {Operation}: {Processed} erfolgreich, {Failures} fehlgeschlagen.", operation, processed, failures);
        await LogStatusAsync(cancellationToken);
        return failures == 0 ? 0 : 1;
    }

    private async Task LogStatusAsync(CancellationToken cancellationToken)
    {
        var legacy = await context.Documents.CountAsync(document => document.StorageKey == null &&
            document.FileContent != null && document.FileContent.Length > 0, cancellationToken);
        var stored = await context.Documents.CountAsync(document => document.StorageKey != null, cancellationToken);
        var copies = await context.Documents.CountAsync(document => document.StorageKey != null && document.FileContent != null, cancellationToken);
        var pending = await context.FileCleanupJobs.CountAsync(cancellationToken);
        logger.LogInformation("Dateibestand: {Legacy} alte Originale, {Stored} MinIO-Referenzen, {Copies} behaltene Datenbankkopien, {Pending} Bereinigungsaufträge.",
            legacy, stored, copies, pending);
    }
}
