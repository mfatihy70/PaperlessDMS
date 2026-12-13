// PURPOSE: "something external still has to be deleted". Survives outages and crashes.
//   int Id
//   CleanupType Type        enum { File, SearchEntry }
//   string Target           MinIO key or document id
//   DateTime NotBefore
//   int Attempts
//
// Used for three cases:
//   1. Upload reservation: created BEFORE writing to MinIO with NotBefore = now + 10 min, removed
//      in the same transaction that saves the document. If the save never happens, the orphan
//      file gets deleted later.
//   2. File replaced or document deleted: File task for the old key, NotBefore = now.
//   3. Document deleted: SearchEntry task for the document id.
// If the reservation is already gone when saving, throw ConflictException ("upload again").
// Processed by CleanupService in the Worker.
