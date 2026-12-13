// What the API returns for documents. Never expose entities directly.
// DocumentDto        : id, title, fileName, contentType, fileSizeBytes, createdAt,
//                      categoryId, categoryName, hasFile, status, summary, tags
// DocumentUpload     : fileName, contentType, length, Stream (no ASP.NET types here)
// DocumentFileDto    : fileName, contentType, content
// DocumentTextDto    : text, hasText                    (the UI needs both names)
// SearchResultDto    : items, isPartial (always false)  (the UI reads it)
// SearchHitDto       : document, score, snippet
