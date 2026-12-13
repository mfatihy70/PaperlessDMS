// PURPOSE: full-text search. PostgreSQL is the truth, Elasticsearch only proposes candidates.
//
// Search(q, fuzzy, page, pageSize)
//   Validate: q not blank, <= 200, no control characters (field "q"); pageSize 1..100 ("pageSize");
//   page >= 1 and page * pageSize <= 10 000 ("page").
//   Ask ISearchIndex, load those ids from the DB, keep Elasticsearch's order, and DROP hits whose
//   document is gone, whose OCR did not succeed, or whose Ocr.JobId differs (file was replaced).
//   IsPartial = a hit was dropped OR any document still has indexing queued/running/failed.
//   TotalCount = IsPartial ? null : total.  HasMore = page * pageSize < total.
//   Do not log the search text.
//
// Reindex()
//   queue Indexing for every document with successful OCR (no new OCR), publish "indexing",
//   return how many.
