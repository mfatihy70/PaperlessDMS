// Startup of the background process (replaces Worker, Indexer and Summarizer).
//   AddInfrastructure, register SearchService (used by RecoveryService)
//   hosted services: OcrConsumer, IndexingConsumer, SummaryConsumer (ONLY if GenAi:Enabled),
//   RecoveryService, CleanupService
//   If GenAI is disabled, log once: summary jobs stay queued, no text is sent to any provider.
//   Before running: apply migrations, then OCR CheckDependenciesAsync.
