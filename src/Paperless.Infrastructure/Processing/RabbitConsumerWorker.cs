using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace Paperless.Infrastructure.Processing;

/// <summary>Gemeinsamer Empfang für OCR, Suche und KI. Bestätigt Nachrichten erst nach dauerhafter Verarbeitung; doppelte Zustellungen prüft das jeweilige Repository.</summary>
public abstract class RabbitConsumerWorker<T>(IServiceScopeFactory scopes, IOptions<ProcessingOptions> options, ILogger logger) : BackgroundService where T : class
{
    protected abstract string QueueName { get; }
    protected abstract string ClientName { get; }
    protected abstract T? Parse(BasicDeliverEventArgs delivery);
    protected abstract Task<bool> TryProcessAsync(IServiceProvider services, T message, CancellationToken cancellationToken);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Worker {Worker} gestartet; Warteschlange {Queue}.", ClientName, QueueName);
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ConsumeAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception) { logger.LogWarning("Empfang für {Queue} unterbrochen ({FailureType}); Verbindung wird erneut aufgebaut.", QueueName, exception.GetType().Name); }
            try { await Task.Delay(TimeSpan.FromSeconds(MessagingLimits.ReconnectDelaySeconds), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
        logger.LogInformation("Worker {Worker} für {Queue} beendet.", ClientName, QueueName);
    }

    private async Task ConsumeAsync(CancellationToken stoppingToken)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        await using var connection = await RabbitTransport.ConnectAsync(options.Value, ClientName, lifetime.Token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: lifetime.Token);
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.ConnectionShutdownAsync += (_, _) => { lifetime.Cancel(); disconnected.TrySetResult(); return Task.CompletedTask; };
        channel.ChannelShutdownAsync += (_, _) => { lifetime.Cancel(); disconnected.TrySetResult(); return Task.CompletedTask; };
        await RabbitTransport.DeclareAsync(channel, lifetime.Token);
        await channel.BasicQosAsync(0, MessagingLimits.ConsumerPrefetchCount, false, lifetime.Token);
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            var receivedMessageId = Guid.TryParse(delivery.BasicProperties.MessageId, out var parsedMessageId) ? parsedMessageId.ToString() : "ungültige Kennung";
            using var loggingScope = logger.BeginScope("Warteschlange {Queue}, Nachricht {MessageId}", QueueName, receivedMessageId);
            logger.LogDebug("Nachricht {MessageId} empfangen; erneute Zustellung: {Redelivered}.", receivedMessageId, delivery.Redelivered);
            try
            {
                var message = delivery.Body.Length is > 0 and <= MessagingLimits.MaxMessageBytes && delivery.BasicProperties.ContentType == "application/json" ? Parse(delivery) : null;
                if (message is null)
                {
                    await channel.BasicRejectAsync(delivery.DeliveryTag, false, lifetime.Token);
                    logger.LogWarning("Ungültige Nachricht in {Queue} an die Fehlerwarteschlange abgegeben.", QueueName);
                    return;
                }
                while (!lifetime.IsCancellationRequested)
                {
                    try
                    {
                        await using var scope = scopes.CreateAsyncScope();
                        if (await TryProcessAsync(scope.ServiceProvider, message, lifetime.Token))
                        {
                            await channel.BasicAckAsync(delivery.DeliveryTag, false, lifetime.Token);
                            logger.LogInformation("Nachricht {MessageId} in {Queue} bearbeitet und Empfang bestätigt.", delivery.BasicProperties.MessageId, QueueName);
                            return;
                        }
                    }
                    catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return; }
                    catch (Exception exception) { logger.LogWarning("Nachricht in {Queue} konnte nicht gespeichert werden ({FailureType}); Empfang bleibt unbestätigt.", QueueName, exception.GetType().Name); }
                    logger.LogDebug("Nachricht wartet auf freie Bearbeitung oder erfolgreiche Speicherung.");
                    await Task.Delay(TimeSpan.FromSeconds(MessagingLimits.BusyRetryDelaySeconds), lifetime.Token);
                }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception exception)
            {
                logger.LogWarning("Bearbeitung in {Queue} unterbrochen ({FailureType}); RabbitMQ muss erneut zustellen.", QueueName, exception.GetType().Name);
                lifetime.Cancel();
                disconnected.TrySetResult();
            }
        };
        await channel.BasicConsumeAsync(QueueName, false, consumer, lifetime.Token);
        logger.LogInformation("Worker wartet auf Nachrichten in {Queue}.", QueueName);
        try { await disconnected.Task.WaitAsync(lifetime.Token); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
}
