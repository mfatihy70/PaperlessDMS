// PURPOSE: CRUD and files for documents. Start reading the backend here.
// Uses: IDocumentRepository, IRepository<Category>, IFileStorage, IMessageQueue, ILogger.
// Every method with an id rejects id <= 0 (InputValidationException "id").
//
// GetAll / GetById        map to DTO, null if missing
//
// Create(upload, categoryId)
//   1. categoryId, if given, must exist                        (error field "categoryId")
//   2. validate the file (error field "file"): not empty, <= 25 MiB, has a name, name <= 255,
//      no control characters, stream readable. Strip any path from the name. Count the bytes while
//      reading; do not trust Length. Invalid content type -> application/octet-stream
//   3. StoreVerified (below)
//   4. new Document with title = name without extension; Ocr.Queue(); add it and remove the
//      upload reservation in ONE SaveChanges
//   5. publish "ocr" and set Ocr.PublishedAt. If publishing fails: only log a warning, the upload
//      still succeeds; RecoveryService in the Worker sends it later.
//
// Update(id, upload?, categoryId)
//   category is always replaced (null = remove it).
//   with a file: StoreVerified -> set new metadata -> ResetForNewFile() -> add File cleanup for the
//   old key (same SaveChanges) -> publish "ocr" -> try to delete the old file right away.
//   without a file: if OCR already succeeded, queue Indexing again and publish "indexing".
//   A concurrent change -> ConflictException (409).
//
// Delete(id)
//   remove the document and add File + SearchEntry cleanup tasks in ONE SaveChanges, then try to
//   delete both right away. Failures are only logged (CleanupService retries).
//
// GetFile(id)
//   read from MinIO, verify length and SHA-256, return name, content type, bytes. null if missing.
//
// private StoreVerified(file)
//   sha256 -> new key -> save reservation -> Write -> Read back -> compare length and hash
