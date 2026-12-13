// DbSets: Documents, Categories, Tags, CleanupTasks. Schema "public".
// OnModelCreating:
//   Document: lengths from Limits; StorageKey unique + IsConcurrencyToken;
//             OwnsOne(Ocr/Indexing/Summarization), State stored as string;
//             Category FK with OnDelete SetNull; many-to-many Tags (cascade removes links only)
//   Tag: unique index on NormalizedName
//   CleanupTask: index on NotBefore
// Also needed: a design-time factory is NOT required if "dotnet ef" runs with --startup-project REST.
// Migrations: delete the old ones and generate one fresh "Initial" into Data/Migrations.
