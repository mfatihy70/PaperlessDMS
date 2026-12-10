using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace Paperless.Infrastructure.Processing;

/// <summary>Versendet gespeicherte Aufträge. Die Outbox schließt die Lücke zwischen erfolgreichem Datenbank-Commit und möglichem RabbitMQ-Ausfall.</summary>
internal sealed class OutboxPublisher(IEnumerable<IOutboxStore> repositories, IOptions<ProcessingOptions> options, ILogger<OutboxPublisher> logger) : BackgroundService
{
    /// <summary>Bedient jeden Speicher in kleinen Paketen. Erst eine Broker-Bestätigung erlaubt das Markieren als versendet; Verarbeitung erfolgt später im Worker.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.DispatchEnabled)
        {
            logger.LogInformation("Outbox-Versand ist deaktiviert; gespeicherte Nachrichten bleiben erhalten.");
            return;
        }
        logger.LogInformation("Outbox-Versand gestartet; höchstens {BatchSize} Nachrichten je Speicher und Durchlauf.", MessagingLimits.MaxMessagesPerStoreAndCycle);
        IConnection? connection = null;
        IChannel? channel = null;
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    foreach (var repository in repositories)
                    {
                        // Jeder Bereich erhält ein eigenes Paket, damit eine volle OCR-Outbox die Suche und KI nicht verdrängt.
                        await repository.RecoverAsync(stoppingToken);
                        for (var count = 0; count < MessagingLimits.MaxMessagesPerStoreAndCycle && !stoppingToken.IsCancellationRequested; count++)
                        {
                            var message = await repository.ClaimAsync(stoppingToken);
                            if (message is null) break;
                            using var scope = logger.BeginScope("Dokument {DocumentId}, Nachricht {MessageId}, Zusammenhang {CorrelationId}",
                                message.DocumentId, message.Id, message.CorrelationId);
                            logger.LogDebug("Outbox-Nachricht {MessageId} reserviert; Versandversuch {Attempt}, Typ {MessageType}.", message.Id, message.PublishAttempts, message.MessageType);
                            var published = false;
                            try
                            {
                                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                                timeout.CancelAfter(TimeSpan.FromSeconds(options.Value.BrokerTimeoutSeconds));
                                if (connection is null || !connection.IsOpen || channel is null || !channel.IsOpen)
                                {
                                    if (channel is not null) await channel.DisposeAsync();
                                    if (connection is not null) await connection.DisposeAsync();
                                    logger.LogInformation("RabbitMQ-Verbindung für den Outbox-Versand wird aufgebaut.");
                                    connection = await RabbitTransport.ConnectAsync(options.Value, "paperless-outbox", timeout.Token);
                                    channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), timeout.Token);
                                    await RabbitTransport.DeclareAsync(channel, timeout.Token);
                                }
                                var properties = new BasicProperties
                                {
                                    Persistent = true,
                                    ContentType = "application/json",
                                    Type = message.MessageType,
                                    MessageId = message.Id.ToString(),
                                    CorrelationId = message.CorrelationId
                                };
                                await channel.BasicPublishAsync(message.Exchange, message.RoutingKey,
                                    mandatory: true, properties, Encoding.UTF8.GetBytes(message.Payload), timeout.Token);
                                published = true;
                                logger.LogInformation("RabbitMQ hat Nachricht {MessageId} bestätigt.", message.Id);
                            }
                            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                            {
                                logger.LogWarning("RabbitMQ hat Nachricht {MessageId} nicht bestätigt ({FailureType}); sie bleibt zum erneuten Versand gespeichert.", message.Id, exception.GetType().Name);
                                if (channel is not null) await channel.DisposeAsync();
                                if (connection is not null) await connection.DisposeAsync();
                                channel = null;
                                connection = null;
                            }
                            await repository.CompleteAsync(message, published, stoppingToken);
                            if (!published) break; // Nach einem Brokerfehler endet dieses Paket. Der nächste Speicher kann ebenfalls einen Versuch machen.
                        }
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception exception)
                {
                    logger.LogWarning("Outbox-Versand vorübergehend nicht möglich ({FailureType}); gespeicherte Nachrichten bleiben in PostgreSQL.", exception.GetType().Name);
                }
                await Task.Delay(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds), stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        finally
        {
            logger.LogInformation("Outbox-Versand wird beendet.");
            if (channel is not null) await channel.DisposeAsync();
            if (connection is not null) await connection.DisposeAsync();
        }
    }
}
