// PURPOSE: the central entity. One table holds the file metadata AND the results of all background work.
//
// File
//   int Id
//   string Title              file name without extension, cut to 255
//   string FileName
//   string ContentType
//   long FileSizeBytes
//   DateTime CreatedAt        UTC
//   string StorageKey         "documents/{guid:N}" in MinIO, NEW key on every upload/replace.
//                             Concurrency token: two parallel replacements -> one gets 409.
//   string FileSha256         hex, checked on every read of the file
//
// Relations
//   int? CategoryId, Category?     deleting a category sets this to null
//   List<Tag> Tags                 many-to-many
//
// Background work (JobStatus is an EF "owned type", so these become columns of this table)
//   JobStatus Ocr
//   JobStatus Indexing
//   JobStatus Summarization
//   long SearchRevision       +1 every time indexing is queued, used as Elasticsearch version
//
// OCR result (null until Ocr succeeded)
//   string? OcrText, string? OcrLanguage, int? PageCount, DateTime? ExtractedAt
//
// Summary result (null until Summarization succeeded)
//   string? Summary, string? SummaryLanguage, string? SummaryProvider, string? SummaryModel,
//   DateTime? SummarizedAt
//
// Method ResetForNewFile(): clear both result blocks, reset Indexing and Summarization to None,
// queue Ocr. Category and tags stay.
