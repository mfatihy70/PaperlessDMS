// PURPOSE: all layer-specific exceptions (Sprint 3). Infrastructure wraps library errors in these.
// Messages must be safe to show to API clients.
//
//   InputValidationException(field, message)        -> 400 validation problem, keyed by field
//   ConflictException(message)                      -> 409
//   StorageUnavailableException                     -> 503
//   StorageIntegrityException                       -> 502  (file missing, wrong size or hash)
//   SearchException(code, message, retryable)       -> retryable ? 503 : 502
//   QueueException                                  -> never reaches the client (see DocumentService)
//   OcrException(code, message, retryable)          -> Worker only
//   SummaryException(code, message, retryable)      -> Worker only
