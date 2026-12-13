// PURPOSE: connection and queue setup. RabbitMqOptions record at the top (config section
// "Processing"): HostName, Port, UserName, Password, VirtualHost, UseSsl, BrokerTimeoutSeconds (10),
// LeaseSeconds (300), MaxAttempts (3), RetryDelaySeconds (10).
//
// For each of ocr / indexing / summary declare:
//   durable quorum queue "paperless.<name>" with a dead-letter exchange
//   durable dead-letter queue "paperless.<name>.dead"
//   limits: x-max-length 10000, overflow reject-publish, x-delivery-limit 20
