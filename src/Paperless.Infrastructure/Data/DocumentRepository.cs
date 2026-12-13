// Extends Repository<Document>, implements IDocumentRepository.
// Lists use AsNoTracking and should not load OcrText (project to the needed columns).
//
// TryClaimAsync: ONE ExecuteUpdate statement
//   WHERE Id = id AND stage.JobId = jobId AND (
//           stage.State = Queued
//        OR (stage.State = RetryScheduled AND stage.NextAttemptAt <= now)
//        OR (stage.State = Running AND stage.UpdatedAt < now - lease AND stage.Attempts < 3))
//   SET State = Running, Attempts + 1, StartedAt = now, UpdatedAt = now
//   return affectedRows == 1
//   This replaces locks and leases: only one consumer can win.
//
// Saving a result: reload the document and write only if stage.JobId is still the claimed one and
// State is Running, inside a transaction with SELECT ... FOR UPDATE on the row.
//
// FindDueJobsAsync returns jobs that are
//   Queued and never published, or published more than 5 min ago
//   RetryScheduled with NextAttemptAt <= now and not published since then
//   Running with UpdatedAt older than the lease (crashed consumer); if Attempts are used up,
//   set Failed with "AttemptLimitReached" instead
