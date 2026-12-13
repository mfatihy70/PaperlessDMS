// PURPOSE: manually assigned label.
//   int Id
//   string Name             trimmed, Unicode normalized (FormKC)
//   string NormalizedName   Name.ToUpperInvariant(), UNIQUE index (so "Tax" and "tax" collide)
//   string? Description     max 1000
//   List<Document> Documents
// Deleting a tag removes the assignments only, never documents.
