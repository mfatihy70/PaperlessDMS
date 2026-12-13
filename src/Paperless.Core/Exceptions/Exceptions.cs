// All layer-specific exceptions in one place (Sprint 3).
// InputValidationException (field, message)  -> HTTP 400
// DataAccessException                         -> HTTP 500
// StorageException, QueueException, SearchException -> HTTP 503
// OcrException, SummaryException              -> only used in the Worker
// Infrastructure catches library exceptions and wraps them in these.
