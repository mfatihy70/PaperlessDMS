// Abstract BackgroundService shared by all consumers:
// connect (retry until RabbitMQ is up) -> receive -> call abstract HandleAsync -> ack.
// On exception: log; requeue once; second failure -> dead queue.
