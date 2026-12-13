// PURPOSE: tag CRUD and assignment to documents.
// Uses: IRepository<Tag>, IDocumentRepository.
//
// CRUD
//   list sorted by Name, then Id
//   Name: not blank, <= 100, no control characters, trim + Normalize(FormKC) (invalid Unicode ->
//   400); check length again after normalizing. Description: <= 1000, no \0, trimmed.
//   Duplicate NormalizedName -> ConflictException "A tag with this name already exists."
//   Update/Delete return false if missing.
//
// GetDocumentTags(documentId)        null if the document is missing, sorted
// SetDocumentTags(documentId, ids)   REPLACES all assignments at once; [] removes all.
//   ids: not null, <= 50, all > 0, no duplicates, all must exist (field "tagIds"), else change nothing.
