using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Paperless.Application.Abstractions;
using Paperless.Application.DTOs;
using Paperless.Application.Exceptions;
using Paperless.Domain.Entities;
using Paperless.Infrastructure.Persistence;
using Paperless.Infrastructure.Search;
using Paperless.Infrastructure.Summarization;

namespace Paperless.Infrastructure.Processing;

/// <summary>Verwaltet den aktuellen OCR-Auftrag. Änderungen sperren zuerst das Dokument, damit Austausch, Löschung und verspätete Worker-Ergebnisse zusammenpassen.</summary>
public sealed class ProcessingRepository(IDbContextFactory<PaperlessDbContext> factory, IOptions<ProcessingOptions> options, ILogger<ProcessingRepository> logger) : IProcessingRepository
{
    public async Task<ProcessingStatusDto?> GetAsync(int documentId, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var row = await (from document in context.Documents.AsNoTracking()
                         where document.Id == documentId
                         join job in context.ProcessingJobs on document.Id equals job.DocumentId into jobs
                         from job in jobs.DefaultIfEmpty()
                         join message in context.ProcessingOutbox on job.CurrentMessageId equals message.Id into messages
                         from message in messages.DefaultIfEmpty()
                         select new
                         {
                             document.Id,
                             document.StorageKey,
                             HasLegacy = document.FileContent != null && document.FileContent.Length > 0,
                             Job = job,
                             PublishedAt = (DateTime?)message.PublishedAt,
                             DeliveryError = message.LastError
                         }).SingleOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        if (row.Job is not { } current)
            return new ProcessingStatusDto
            {
                DocumentId = documentId,
                State = row.StorageKey is not null ? "NotQueued" : row.HasLegacy ? "RequiresMigration" : "NoOriginal"
            };
        return new ProcessingStatusDto
        {
            DocumentId = documentId,
            JobId = current.JobId,
            State = current.State.ToString(),
            Attempts = current.Attempts,
            CreatedAt = current.CreatedAt,
            UpdatedAt = current.UpdatedAt,
            StartedAt = current.StartedAt,
            FinishedAt = current.FinishedAt,
            NextAttemptAt = current.NextAttemptAt,
            PublishedAt = row.PublishedAt,
            LastErrorCode = current.LastErrorCode ?? (row.DeliveryError is not null ? "BrokerUnavailable" : null),
            LastError = current.LastError ?? row.DeliveryError
        };
    }

    /// <summary>Plant nur fehlende oder fehlgeschlagene Arbeit erneut. Ein bereits fertiges oder laufendes Original wird nicht doppelt verarbeitet.</summary>
    public async Task<ProcessingStatusDto?> RetryAsync(int documentId, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using (var transaction = await context.Database.BeginTransactionAsync(cancellationToken))
        {
            await LockDocumentAsync(context, documentId, cancellationToken);
            var document = await context.Documents.AsNoTracking().Where(d => d.Id == documentId)
                .Select(d => new Document { Id = d.Id, StorageKey = d.StorageKey, FileSha256 = d.FileSha256, FileSizeBytes = d.FileSizeBytes })
                .SingleOrDefaultAsync(cancellationToken);
            if (document is null) return null;
            if (document.StorageKey is null || document.FileSha256 is null || document.FileSizeBytes <= 0)
                throw new ApplicationConflictException("A verified original in MinIO is required. Migrate a legacy original or upload a file first.");
            var job = await context.ProcessingJobs.SingleOrDefaultAsync(j => j.DocumentId == documentId, cancellationToken);
            if (job is not null && job.StorageKey == document.StorageKey && job.State is not (ProcessingState.Failed or ProcessingState.ReadyForOcr))
                throw new ApplicationConflictException("This original is already scheduled, being processed or has a completed OCR result.");
            await ProcessingScheduler.ScheduleAsync(context, document, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        logger.LogInformation("OCR für Dokument {DocumentId} erneut vorgemerkt.", documentId);
        return await GetAsync(documentId, cancellationToken);
    }

    /// <summary>Vergibt eine befristete Bearbeitungsfreigabe. Ein anderer Worker wartet; nach einem Absturz kann die Freigabe ablaufen.</summary>
    public async Task<PreparationClaimResult> ClaimAsync(PrepareDocumentMessage message, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockDocumentAsync(context, message.DocumentId, cancellationToken);
        var job = await context.ProcessingJobs.SingleOrDefaultAsync(j => j.DocumentId == message.DocumentId, cancellationToken);
        if (!Matches(job, message) || job!.State is ProcessingState.OcrCompleted or ProcessingState.Failed)
        {
            logger.LogDebug("OCR-Nachricht {MessageId} für Dokument {DocumentId} ist erledigt oder überholt.", message.MessageId, message.DocumentId);
            return new(false, null);
        }
        var now = DateTime.UtcNow;
        if (((job.State is ProcessingState.Processing or ProcessingState.RecognizingText) && job.LeaseUntil > now) || job.NextAttemptAt > now)
            return new(true, null);
        if (job.Attempts >= options.Value.MaxAttempts)
        {
            ProcessingScheduler.Fail(context, job, "AttemptLimitReached", "The processing attempt limit was reached after interrupted worker attempts.");
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            logger.LogError("OCR-Auftrag für Dokument {DocumentId} nach {Attempts} unterbrochenen Versuchen endgültig beendet.", job.DocumentId, job.Attempts);
            return new(false, null);
        }
        job.State = ProcessingState.Processing;
        job.Attempts++;
        job.UpdatedAt = now;
        job.StartedAt = now;
        job.NextAttemptAt = null;
        job.LeaseId = Guid.NewGuid();
        job.LeaseUntil = now.AddSeconds(options.Value.LeaseSeconds);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("OCR-Auftrag {JobId} für Dokument {DocumentId} übernommen; Versuch {Attempt}, Freigabe bis {LeaseUntil}.", job.JobId, job.DocumentId, job.Attempts, job.LeaseUntil);
        return new(false, new PreparationClaim(message, job.LeaseId.Value, job.FileSha256, job.FileSizeBytes));
    }

    public async Task<bool> StartOcrAsync(PreparationClaim claim, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockDocumentAsync(context, claim.Message.DocumentId, cancellationToken);
        var job = await context.ProcessingJobs.SingleOrDefaultAsync(j => j.DocumentId == claim.Message.DocumentId, cancellationToken);
        if (!Matches(job, claim.Message) || job!.State != ProcessingState.Processing || job.LeaseId != claim.LeaseId) return false;
        job.State = ProcessingState.RecognizingText;
        job.UpdatedAt = DateTime.UtcNow;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Speichert nur ein Ergebnis mit noch passender Auftrags- und Freigabe-ID. OCR-Text, Suchauftrag und KI-Auftrag werden gemeinsam bestätigt.</summary>
    public async Task FinishAsync(PreparationClaim claim, OcrExtraction? extraction, string? errorCode, string? error, bool retryable, CancellationToken cancellationToken)
    {
        if (errorCode is null && extraction is null) throw new ArgumentException("Successful OCR requires an extraction result.", nameof(extraction));
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        await LockDocumentAsync(context, claim.Message.DocumentId, cancellationToken);
        var job = await context.ProcessingJobs.SingleOrDefaultAsync(j => j.DocumentId == claim.Message.DocumentId, cancellationToken);
        if (!Matches(job, claim.Message) || job!.State is not (ProcessingState.Processing or ProcessingState.RecognizingText) || job.LeaseId != claim.LeaseId)
        {
            logger.LogDebug("Verspätetes OCR-Ergebnis für Dokument {DocumentId}, Auftrag {JobId} verworfen.", claim.Message.DocumentId, claim.Message.JobId);
            return;
        }
        job.UpdatedAt = DateTime.UtcNow;
        job.LeaseId = null;
        job.LeaseUntil = null;
        if (errorCode is null)
        {
            job.State = ProcessingState.OcrCompleted;
            job.FinishedAt = job.UpdatedAt;
            job.LastError = job.LastErrorCode = null;
            context.DocumentTexts.Add(new DocumentText
            {
                DocumentId = job.DocumentId,
                JobId = job.JobId,
                StorageKey = job.StorageKey,
                Text = extraction!.Text,
                Language = extraction.Language,
                PageCount = extraction.PageCount,
                ExtractedAt = job.UpdatedAt
            });
        }
        else if (retryable && job.Attempts < options.Value.MaxAttempts)
        {
            job.State = ProcessingState.RetryScheduled;
            job.LastErrorCode = errorCode;
            job.LastError = error;
            job.NextAttemptAt = job.UpdatedAt.AddSeconds(options.Value.RetryDelaySeconds * job.Attempts);
            ProcessingScheduler.Enqueue(context, job, job.NextAttemptAt.Value);
        }
        else
        {
            ProcessingScheduler.Fail(context, job, errorCode, error!);
        }
        await context.SaveChangesAsync(cancellationToken);
        if (job.State == ProcessingState.OcrCompleted)
        {
            await SearchIndexScheduler.QueueAsync(context, job.DocumentId, cancellationToken);
            await SummaryScheduler.QueueAsync(context, job.DocumentId, job.JobId, cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        var level = job.State == ProcessingState.Failed ? LogLevel.Error : job.State == ProcessingState.RetryScheduled ? LogLevel.Warning : LogLevel.Information;
        logger.Log(level, "OCR-Auftrag {JobId} für Dokument {DocumentId} gespeichert: {State}, Versuch {Attempt}, Fehlercode {ErrorCode}, nächster Versuch {NextAttemptAt}.",
            job.JobId, job.DocumentId, job.State, job.Attempts, job.LastErrorCode, job.NextAttemptAt);
    }

    private static bool Matches(DocumentProcessingJob? job, PrepareDocumentMessage message) =>
        job is not null && job.JobId == message.JobId && job.CurrentMessageId == message.MessageId && job.StorageKey == message.StorageKey;

    /// <summary>Gibt ausschließlich den OCR-Text der aktuellen Originaldatei zurück; ein alter Text darf nach Dateiaustausch nicht sichtbar bleiben.</summary>
    public async Task<DocumentTextDto?> GetTextAsync(int documentId, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var row = await (from document in context.Documents.AsNoTracking()
                         where document.Id == documentId
                         join job in context.ProcessingJobs on document.Id equals job.DocumentId into jobs
                         from job in jobs.DefaultIfEmpty()
                         join text in context.DocumentTexts on document.Id equals text.DocumentId into texts
                         from text in texts.DefaultIfEmpty()
                         select new
                         {
                             Available = text != null && job != null && job.State == ProcessingState.OcrCompleted &&
                                 text.JobId == job.JobId && text.StorageKey == document.StorageKey,
                             Text = text
                         }).SingleOrDefaultAsync(cancellationToken);
        if (row is null) return null;
        if (!row.Available) throw new ApplicationConflictException("No OCR result is available for the current original. Read its processing status for details.");
        return new DocumentTextDto
        {
            DocumentId = documentId,
            JobId = row.Text.JobId,
            Text = row.Text.Text,
            Language = row.Text.Language,
            PageCount = row.Text.PageCount,
            ExtractedAt = row.Text.ExtractedAt
        };
    }

    // Immer zuerst dieselbe Dokumentzeile sperren: Upload, Dateiaustausch und Löschung können dadurch kein veraltetes Ergebnis aktivieren.
    private static Task<int> LockDocumentAsync(PaperlessDbContext context, int documentId, CancellationToken cancellationToken) =>
        context.Database.ExecuteSqlInterpolatedAsync($"SELECT \"Id\" FROM public.\"Documents\" WHERE \"Id\" = {documentId} FOR UPDATE", cancellationToken);
}
