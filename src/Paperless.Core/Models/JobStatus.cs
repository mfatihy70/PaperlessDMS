// PURPOSE: state of ONE background step for one document. All retry rules live here, once.
//
// enum JobState { None, Queued, Running, RetryScheduled, Succeeded, Failed }
//
// Fields
//   Guid JobId                new on every Queue(). A message or result with another JobId is outdated.
//   JobState State
//   int Attempts
//   DateTime? CreatedAt, UpdatedAt, StartedAt, FinishedAt, NextAttemptAt, PublishedAt
//   string? ErrorCode         stable code, e.g. "StorageUnavailable"
//   string? Error             safe text for the API: no secrets, no exception details
//
// Methods
//   Queue()                   new JobId, State=Queued, Attempts=0, clear times and errors
//   Succeed()                 State=Succeeded, FinishedAt=now, clear errors
//   Fail(code, error, retryable, maxAttempts=3, delaySeconds=10)
//       retryable and Attempts < maxAttempts
//           -> RetryScheduled, NextAttemptAt = now + delaySeconds * Attempts
//       else -> Failed, FinishedAt=now
//
// Claiming a job (Attempts++, State=Running) is done atomically in DocumentRepository.
