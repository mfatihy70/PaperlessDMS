// PURPOSE: responses of the status, summary and search endpoints.
//
// ProcessingStatusDto    (GET {id}/processing)
//   DocumentId, JobId?, State, Attempts, CreatedAt, UpdatedAt, StartedAt, FinishedAt,
//   NextAttemptAt, PublishedAt, LastErrorCode, LastError
//   State: NoOriginal | NotQueued | Queued | RecognizingText | RetryScheduled | OcrCompleted | Failed
//
// DocumentIndexingDto    (GET {id}/indexing)
//   DocumentId, Revision?, State, HasOcrText, Attempts, UpdatedAt, CompletedAt, NextAttemptAt,
//   LastErrorCode, LastError
//   State: NotQueued | AwaitingOcr | Queued | Indexing | RetryScheduled | Indexed | Failed
//
// SummaryStatusDto       (GET {id}/summarization)
//   DocumentId, JobId?, SourceJobId? (= Ocr.JobId), State, Attempts, CreatedAt, UpdatedAt,
//   FinishedAt, NextAttemptAt, PublishedAt, LastErrorCode, LastError
//   State: AwaitingOcr | Queued | Summarizing | RetryScheduled | Completed | Failed
//
// DocumentSummaryDto     (GET {id}/summary)
//   DocumentId, JobId, SourceJobId, Text, Language, Provider ("Gemini" or "None"), Model?, GeneratedAt
