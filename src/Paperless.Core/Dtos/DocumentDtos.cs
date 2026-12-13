// PURPOSE: what goes over HTTP for documents. Property names must stay exactly like this
// (the Angular UI reads them). Add XML <summary> comments so Swagger describes every field.
//
// DocumentResponseDto (record)
//   Id, Title, FileName, ContentType, FileSizeBytes, CreatedAt,
//   CategoryId?, CategoryName?, HasFile (= StorageKey is not null)
// DocumentUpload (record)          FileName, ContentType?, Length, Stream Content  (no ASP.NET types)
// DocumentFileDto (record)         FileName, ContentType, byte[] Content
// DocumentTextDto                  DocumentId, JobId, Text, HasText (computed: not blank),
//                                  Language, PageCount, ExtractedAt
// AssignTagsRequest                int[] TagIds   [Required, MaxLength(50)]
