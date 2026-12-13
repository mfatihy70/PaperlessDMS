//   WriteAsync(document)                  documentId, jobId, title, fileName, text; version = SearchRevision
//   RemoveAsync(documentId)
//   SearchAsync(query, fuzzy, page, pageSize) -> total + list of (documentId, jobId, score, snippet)
//   EnsureIndexAsync() -> bool            true if the index had to be created (= it was lost)
