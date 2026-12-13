// Queue "ocr".
//   1. TryClaim(Ocr). false -> return (outdated, busy or already done)
//   2. read file from MinIO, verify length + SHA-256
//   3. OCR
//   4. save only if the JobId is still current: text, language, pages, ExtractedAt, Ocr.Succeed(),
//      Indexing.Queue() + SearchRevision++, Summarization.Queue()    all in ONE save
//   5. publish "indexing" and "summary"
// Errors -> Ocr.Fail(...):
//   StorageUnavailableException   "StorageUnavailable", retryable
//   StorageIntegrityException     "IntegrityCheckFailed"
//   OcrException                  its code / message / retryable
//   When finally Failed: publish to the dead queue and remove any old search entry.
// Sprint 3 check: log clearly that the document was received.
