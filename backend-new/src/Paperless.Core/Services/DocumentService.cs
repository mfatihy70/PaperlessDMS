// All document use cases. Read this file to understand the REST side.
//
// Upload : validate -> IFileStorage.Save -> repository.Add (Pending)
//          -> IMessageQueue.Publish("ocr"). If publish fails: set Failed, log it.
// Update : new file -> save under new key, clear OcrText/Summary, Pending, publish "ocr",
//          delete old file. Also changes the category.
// Delete : repository.Delete -> storage.Delete -> search.Remove (log failures)
// Get    : list, by id, file download, OCR text
// Search : ISearchIndex.Search -> load those ids from the DB (skips deleted ones)
//          -> SearchResultDto
// Tags   : replace the tags of a document
// Retry  : publish "ocr" again
