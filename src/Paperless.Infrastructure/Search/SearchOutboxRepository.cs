using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Paperless.Domain.Entities;
using Paperless.Infrastructure.Persistence;
using Paperless.Infrastructure.Processing;

namespace Paperless.Infrastructure.Search;

/// <summary>Speichert den Versandstand für Suchindex. Eine kurze Reservierung verhindert gleichzeitigen Versand; nach einem Absturz läuft sie ab.</summary>
internal sealed class SearchOutboxRepository(IDbContextFactory<PaperlessDbContext> factory, IOptions<ProcessingOptions> options, ILogger<SearchOutboxRepository>? logger = null) : IOutboxStore
{
    private readonly ILogger<SearchOutboxRepository> _logger = logger ?? NullLogger<SearchOutboxRepository>.Instance;

    /// <summary>Gibt noch benötigte Aufträge nach unterbrochener Bearbeitung wieder frei und räumt überholte bzw. alte bestätigte Fehlermeldungen auf.</summary>
    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var cutoff = now.AddSeconds(-options.Value.RedeliverySeconds);
        var recovered = await context.SearchOutbox.Where(message => !message.IsDeadLetter && message.PublishedAt != null &&
            (message.PublishLeaseUntil == null || message.PublishLeaseUntil < now) && context.SearchIndexJobs.Any(job =>
                job.MessageId == message.Id && ((job.State == SearchIndexState.Indexing && job.LeaseUntil < now) ||
                    ((job.State == SearchIndexState.Queued || job.State == SearchIndexState.RetryScheduled) && message.PublishedAt < cutoff))))
            .ExecuteUpdateAsync(set => set.SetProperty(message => message.PublishedAt, (DateTime?)null).SetProperty(message => message.AvailableAt, now), cancellationToken);
        var superseded = await context.SearchOutbox.Where(message => !message.IsDeadLetter && !context.SearchIndexJobs.Any(job => job.MessageId == message.Id) &&
            (message.PublishLeaseUntil == null || message.PublishLeaseUntil < now)).ExecuteDeleteAsync(cancellationToken);
        var retention = now.AddDays(-MessagingLimits.PublishedFailureRetentionDays);
        var retired = await context.SearchOutbox.Where(message => message.IsDeadLetter && message.PublishedAt < retention).ExecuteDeleteAsync(cancellationToken);
        if (recovered + superseded + retired > 0)
            _logger.LogInformation("Suchindex-Outbox: {Recovered} erneut vorgemerkt, {Superseded} überholte Nachrichten und {Retired} alte bestätigte Fehler entfernt.",
                recovered, superseded, retired);
    }

    /// <summary>Reserviert eine fällige Nachricht kurz in PostgreSQL. Die Sperre wird vor dem Netzwerkzugriff freigegeben, damit andere Arbeit nicht warten muss.</summary>
    public async Task<OutboxDelivery?> ClaimAsync(CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var message = await context.SearchOutbox.FromSqlInterpolated($"""
            SELECT * FROM public."SearchOutbox"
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
        return new OutboxDelivery(message.Id, message.DocumentId, message.Revision.ToString(CultureInfo.InvariantCulture), message.Payload,
            message.PublishLeaseId.Value, message.PublishAttempts,
            message.IsDeadLetter ? RabbitTransport.IndexDeadExchange : RabbitTransport.IndexExchange,
            message.IsDeadLetter ? RabbitTransport.DeadRoutingKey : RabbitTransport.IndexRoutingKey,
            message.IsDeadLetter ? "index-failed.v1" : "index-document.v1");
    }

    /// <summary>Speichert die Broker-Bestätigung nur für die eigene Reservierung. Ohne Bestätigung bleibt die Nachricht für einen späteren Versuch erhalten.</summary>
    public async Task CompleteAsync(OutboxDelivery message, bool published, CancellationToken cancellationToken)
    {
        await using var context = await factory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var retryAt = now.AddSeconds(Math.Min(MessagingLimits.MaxPublishRetrySeconds, options.Value.PollIntervalSeconds * Math.Min(message.PublishAttempts, MessagingLimits.MaxRetryBackoffFactor)));
        await context.SearchOutbox.Where(row => row.Id == message.Id && row.PublishLeaseId == message.PublishLeaseId)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.PublishedAt, published ? now : (DateTime?)null)
                .SetProperty(row => row.LastError, published ? null : "RabbitMQ has not confirmed index delivery. The saved message will be sent again.")
                .SetProperty(row => row.AvailableAt, retryAt).SetProperty(row => row.PublishLeaseId, (Guid?)null)
                .SetProperty(row => row.PublishLeaseUntil, (DateTime?)null), cancellationToken);
    }
}
