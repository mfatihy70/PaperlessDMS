// The central entity. One table holds everything about a document.
// Id, Title, FileName, ContentType, FileSizeBytes, CreatedAt
// StorageKey          : object name in MinIO (new key on every upload)
// Status              : enum DocumentStatus { Pending, OcrDone, Failed }
// OcrText             : string?, filled by OcrConsumer
// Summary             : string?, filled by SummaryConsumer
// CategoryId, Category: optional, one category
// Tags                : List<Tag>, many-to-many (EF creates the join table)
