// ONE IExceptionHandler. Return ProblemDetails (application/problem+json) and log a warning.
//   InputValidationException      400, validation problem with errors[field]
//   ConflictException             409 "Document changed concurrently" / conflict text
//   StorageUnavailableException   503 "File storage unavailable"
//   StorageIntegrityException     502 "Stored original unavailable or damaged"
//   SearchException               retryable ? 503 : 502, "Search service unavailable"
//   anything else                 return false (-> generic 500 without details)
