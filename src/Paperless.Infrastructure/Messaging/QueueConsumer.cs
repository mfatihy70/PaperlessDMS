// Abstract BackgroundService shared by all three consumers.
//   abstract QueueName; abstract Task HandleAsync(IServiceProvider scope, JobMessage, token)
//
//   loop: connect, declare topology, prefetch 1, consume.
//         If the connection drops or RabbitMQ is not up yet: wait 5 s and start again.
//   per message:
//     invalid (not JSON, > 8 KB, DocumentId <= 0, empty JobId) -> reject without requeue (dead queue)
//     else: new DI scope -> HandleAsync -> ack
//     unexpected exception (e.g. database down) -> do not ack; reconnect so RabbitMQ redelivers
//   log with a scope containing queue, DocumentId and JobId.
