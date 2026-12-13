// IMessageQueue implementation.
//   keep one connection and channel (rebuild after an error), publisher confirms ON
//   persistent message, content type application/json, mandatory = true
//   any failure or timeout -> QueueException
//   also offer PublishDeadAsync(queue, message, errorCode, error) for permanently failed jobs
