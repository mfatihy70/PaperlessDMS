// Queue "indexing".
//   TryClaim(Indexing) -> load document (needs successful OCR) -> ISearchIndex.WriteAsync
//   -> Indexing.Succeed()
//   SearchException -> Indexing.Fail(code, message, retryable); finally failed -> dead queue
//   Never changes OCR results.
