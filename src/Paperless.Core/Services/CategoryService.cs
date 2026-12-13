// PURPOSE: category CRUD with IRepository<Category>.
//   Name: not blank, <= 100, trimmed before saving (field "name"). id <= 0 -> field "id".
//   Update/Delete return false if missing. Delete keeps the documents.
//   Renaming needs no reindexing (the category is not in the search index).
//   Log create/update/delete.
