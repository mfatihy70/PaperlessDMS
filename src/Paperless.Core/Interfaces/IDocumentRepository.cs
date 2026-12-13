// Extends IRepository<Document> with what documents and background work need:
//   GetWithRelationsAsync(id), GetAllWithRelationsAsync()      include Category and Tags
//   GetByIdsAsync(ids)                                         for search results
//   AddCleanupAsync(type, target, notBefore)                   saved immediately (upload reservation)
//   TryClaimAsync(documentId, jobId, stage, lease)             atomic, returns false if outdated/busy
//   FindDueJobsAsync(now)                                      jobs that (again) need a message
//   GetDueCleanupsAsync(now, max), GetPendingIndexingAsync()
// "stage" is an enum JobStage { Ocr, Indexing, Summarization }.
