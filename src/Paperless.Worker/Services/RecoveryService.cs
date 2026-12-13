// PURPOSE: makes sure no job is lost (RabbitMQ down during upload, crashed consumer, retries).
// This replaces the outbox tables. BackgroundService, every 2 seconds:
//   FindDueJobsAsync -> publish each to its queue -> set PublishedAt
//      on failure store "BrokerUnavailable" as delivery error and try again next round
//      skip summary jobs while GenAI is disabled
//      max 25 per queue and round
// Every 30 seconds:
//   EnsureIndexAsync() == true (index was lost) -> SearchService.Reindex()
//   indexing jobs Failed with "SearchUnavailable" -> queue again (max 100)
// Catch and log all errors; the loop must never stop.
