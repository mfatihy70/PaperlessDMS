// PURPOSE: what the user can see and restart about background work.
// Returns null if the document does not exist (-> 404). id <= 0 -> InputValidationException.
//
// GetProcessing(id), GetIndexing(id), GetSummarization(id)
//   status DTOs. If the last publish failed, show LastErrorCode "BrokerUnavailable".
//
// GetText(id)       only if Ocr succeeded, else ConflictException "No OCR result is available..."
// GetSummary(id)    only if Summarization succeeded, else ConflictException
//
// RetryProcessing(id)     allowed when Ocr is None or Failed, else 409. Needs a stored file (409).
//                         Clears old results, queues Ocr, publishes "ocr".
// RetryIndexing(id)       allowed when Indexing is None or Failed, else 409. Publishes "indexing".
// RetrySummarization(id)  needs successful OCR (409). Allowed when None or Failed, else 409.
//                         Reuses the OCR text, publishes "summary".
// A publish failure here is only logged (RecoveryService sends it later).
