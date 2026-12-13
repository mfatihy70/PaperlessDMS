// Moq all interfaces (no real database).
//   GetAll maps metadata, category name and HasFile
//   GetById missing -> null
//   Create stores a verified original, derives metadata, queues OCR, publishes
//   Create empty file / too large -> exception, nothing saved
//   Create succeeds although publishing fails
//   GetFile returns bytes; missing -> null; wrong hash -> StorageIntegrityException
//   Update with file replaces metadata and adds cleanup for the old key
//   Update without file changes only the category
//   Update/Delete missing -> false
//   Delete removes and adds cleanup tasks
