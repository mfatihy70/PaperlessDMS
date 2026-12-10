using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Paperless.Domain.Entities;
using Paperless.Infrastructure.Persistence;

namespace Paperless.Infrastructure.Processing;

/// <summary>Speichert den Versandstand für OCR. Eine kurze Reservierung verhindert gleichzeitigen Versand; nach einem Absturz läuft sie ab.</summary>
internal sealed class OutboxRepository(IDbContextFactory<PaperlessDbContext> factory, IOptions<ProcessingOptions> options, ILogger<OutboxRepository>? logger = null) : IOutboxStore
{
    private readonly ILogger<OutboxRepository> _logger = logger ?? NullLogger<OutboxRepository>.Instance;

    /// <summary>Gibt noch benötigte Aufträge nach unterbrochener Bearbeitung wieder frei und räumt überholte bzw. alte bestätigte Fehlermeldungen auf.</summary>
    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var cutoff = now.AddSeconds(-options.Value.RedeliverySeconds);
        // Aktuelle Nachrichten bleiben für einen Wiederanlauf nach Absturz oder verlorener Zustellung erhalten.
        var recovered = await context.ProcessingOutbox.Where(m => !m.IsDeadLetter && m.PublishedAt != null &&
            (m.PublishLeaseUntil == null || m.PublishLeaseUntil < now) && context.ProcessingJobs.Any(j =>
                j.CurrentMessageId == m.Id &&
                (((j.State == ProcessingState.Processing || j.State == ProcessingState.RecognizingText) && j.LeaseUntil < now) ||
                 ((j.State == ProcessingState.Queued || j.State == ProcessingState.RetryScheduled || j.State == ProcessingState.ReadyForOcr) && m.PublishedAt < cutoff))))
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.PublishedAt, (DateTime?)null)
                .SetProperty(m => m.AvailableAt, now), cancellationToken);
        var superseded = await context.ProcessingOutbox.Where(m => !m.IsDeadLetter && !context.ProcessingJobs.Any(j => j.CurrentMessageId == m.Id) &&
            (m.PublishLeaseUntil == null || m.PublishLeaseUntil < now)).ExecuteDeleteAsync(cancellationToken);
        var retention = now.AddDays(-MessagingLimits.PublishedFailureRetentionDays);
        var retired = await context.ProcessingOutbox.Where(m => m.IsDeadLetter && m.PublishedAt < retention).ExecuteDeleteAsync(cancellationToken);
        if (recovered + superseded + retired > 0)
            _logger.LogInformation("OCR-Outbox: {Recovered} erneut vorgemerkt, {Superseded} überholte Nachrichten und {Retired} alte bestätigte Fehler entfernt.",
                recovered, superseded, retired);
    }

    /// <summary>Reserviert eine fällige Nachricht kurz in PostgreSQL. Die Sperre wird vor dem Netzwerkzugriff freigegeben, damit andere Arbeit nicht warten muss.</summary>
    public async Task<OutboxDelivery?> ClaimAsync(CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var message = await context.ProcessingOutbox.FromSqlInterpolated($"""
            SELECT * FROM public."ProcessingOutbox"
            WHERE "PublishedAt" IS NULL AND "AvailableAt" <= {now}
              AND ("PublishLeaseUntil" IS NULL OR "PublishLeaseUntil" < {now})
            ORDER BY "AvailableAt", "CreatedAt" LIMIT 1 FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(cancellationToken);
        if (message is null) return null;
        message.PublishLeaseId = Guid.NewGuid();
        message.PublishLeaseUntil = now.AddSeconds(options.Value.BrokerTimeoutSeconds + MessagingLimits.PublishLeaseBufferSeconds);
        message.PublishAttempts++;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new OutboxDelivery(message.Id, message.DocumentId, message.JobId.ToString(), message.Payload,
            message.PublishLeaseId.Value, message.PublishAttempts,
            message.IsDeadLetter ? RabbitTransport.DeadExchange : RabbitTransport.Exchange,
            message.IsDeadLetter ? RabbitTransport.DeadRoutingKey : RabbitTransport.RoutingKey,
            message.IsDeadLetter ? "preparation-failed.v1" : "prepare-document.v1");
    }

    /// <summary>Speichert die Broker-Bestätigung nur für die eigene Reservierung. Ohne Bestätigung bleibt die Nachricht für einen späteren Versuch erhalten.</summary>
    public async Task CompleteAsync(OutboxDelivery message, bool published, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var retryAt = now.AddSeconds(Math.Min(MessagingLimits.MaxPublishRetrySeconds, options.Value.PollIntervalSeconds * Math.Min(message.PublishAttempts, MessagingLimits.MaxRetryBackoffFactor)));
        await context.ProcessingOutbox.Where(m => m.Id == message.Id && m.PublishLeaseId == message.PublishLeaseId)
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.PublishedAt, published ? now : (DateTime?)null)
                .SetProperty(m => m.LastError, published ? null : "RabbitMQ has not confirmed delivery. The saved message will be sent again.")
                .SetProperty(m => m.AvailableAt, retryAt)
                .SetProperty(m => m.PublishLeaseId, (Guid?)null)
                .SetProperty(m => m.PublishLeaseUntil, (DateTime?)null), cancellationToken);
    }
}
