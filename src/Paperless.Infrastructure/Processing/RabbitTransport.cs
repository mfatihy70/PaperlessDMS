using RabbitMQ.Client;

namespace Paperless.Infrastructure.Processing;

/// <summary>Richtet dauerhafte Warteschlangen ein. Normale und endgültig fehlgeschlagene Aufträge bleiben getrennt, damit Fehler untersuchbar sind.</summary>
internal static class RabbitTransport
{
    internal const string Exchange = "paperless.processing";
    internal const string Queue = "paperless.document-preparation";
    internal const string DeadExchange = "paperless.processing.dead";
    internal const string DeadQueue = "paperless.document-preparation.dead";
    internal const string RoutingKey = "prepare";
    internal const string DeadRoutingKey = "dead";
    internal const string IndexExchange = "paperless.indexing";
    internal const string IndexQueue = "paperless.document-indexing";
    internal const string IndexDeadExchange = "paperless.indexing.dead";
    internal const string IndexDeadQueue = "paperless.document-indexing.dead";
    internal const string IndexRoutingKey = "index";
    internal const string SummaryExchange = "paperless.summarization";
    internal const string SummaryQueue = "paperless.document-summarization";
    internal const string SummaryDeadExchange = "paperless.summarization.dead";
    internal const string SummaryDeadQueue = "paperless.document-summarization.dead";
    internal const string SummaryRoutingKey = "summarize";

    internal static async Task<IConnection> ConnectAsync(ProcessingOptions options, string name, CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory
        {
            HostName = options.HostName,
            Port = options.Port,
            UserName = options.UserName,
            Password = options.Password,
            VirtualHost = options.VirtualHost,
            // Publisher und Worker bauen nach einem Fehler selbst neu auf und behandeln auch einen fehlgeschlagenen Erststart.
            AutomaticRecoveryEnabled = false,
            // Ein Zeitlimit umfasst auch Adress-Fallback und Kanaleinrichtung. Die Verbindung wird anschließend wiederverwendet.
            RequestedConnectionTimeout = TimeSpan.FromSeconds(options.BrokerTimeoutSeconds / MessagingLimits.ConnectionTimeoutDivisor),
            ContinuationTimeout = TimeSpan.FromSeconds(options.BrokerTimeoutSeconds),
            RequestedHeartbeat = TimeSpan.FromSeconds(MessagingLimits.HeartbeatSeconds),
            Ssl = new SslOption { Enabled = options.UseSsl, ServerName = options.HostName }
        };
        return await factory.CreateConnectionAsync(name, cancellationToken);
    }

    /// <summary>Verwendet Quorum-Warteschlangen für bestätigte Weiterleitung in die Fehlerwarteschlange. Der lokale Einzelserver erhält dadurch keine zusätzliche Ausfallsicherheit gegen einen Serververlust.</summary>
    internal static async Task DeclareAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(DeadExchange, ExchangeType.Direct, durable: true, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(DeadQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum", ["x-overflow"] = "reject-publish", ["x-max-length"] = MessagingLimits.MaxQueuedMessages },
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(DeadQueue, DeadExchange, DeadRoutingKey, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Direct, durable: true, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(Queue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-dead-letter-exchange"] = DeadExchange,
                ["x-dead-letter-routing-key"] = DeadRoutingKey,
                ["x-dead-letter-strategy"] = "at-least-once",
                ["x-overflow"] = "reject-publish",
                ["x-delivery-limit"] = MessagingLimits.MaxBrokerDeliveries,
                ["x-max-length"] = MessagingLimits.MaxQueuedMessages
            }, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(Queue, Exchange, RoutingKey, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(IndexDeadExchange, ExchangeType.Direct, durable: true, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(IndexDeadQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum", ["x-overflow"] = "reject-publish", ["x-max-length"] = MessagingLimits.MaxQueuedMessages },
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(IndexDeadQueue, IndexDeadExchange, DeadRoutingKey, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(IndexExchange, ExchangeType.Direct, durable: true, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(IndexQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-dead-letter-exchange"] = IndexDeadExchange,
                ["x-dead-letter-routing-key"] = DeadRoutingKey,
                ["x-dead-letter-strategy"] = "at-least-once",
                ["x-overflow"] = "reject-publish",
                ["x-delivery-limit"] = MessagingLimits.MaxBrokerDeliveries,
                ["x-max-length"] = MessagingLimits.MaxQueuedMessages
            }, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(IndexQueue, IndexExchange, IndexRoutingKey, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(SummaryDeadExchange, ExchangeType.Direct, durable: true, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(SummaryDeadQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum", ["x-overflow"] = "reject-publish", ["x-max-length"] = MessagingLimits.MaxQueuedMessages },
            cancellationToken: cancellationToken);
        await channel.QueueBindAsync(SummaryDeadQueue, SummaryDeadExchange, DeadRoutingKey, cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(SummaryExchange, ExchangeType.Direct, durable: true, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(SummaryQueue, durable: true, exclusive: false, autoDelete: false,
            arguments: new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-dead-letter-exchange"] = SummaryDeadExchange,
                ["x-dead-letter-routing-key"] = DeadRoutingKey,
                ["x-dead-letter-strategy"] = "at-least-once",
                ["x-overflow"] = "reject-publish",
                ["x-delivery-limit"] = MessagingLimits.MaxBrokerDeliveries,
                ["x-max-length"] = MessagingLimits.MaxQueuedMessages
            }, cancellationToken: cancellationToken);
        await channel.QueueBindAsync(SummaryQueue, SummaryExchange, SummaryRoutingKey, cancellationToken: cancellationToken);
    }
}
