// BackgroundService, every 30 seconds, up to 25 due CleanupTasks:
//   File:        if a document still uses the key -> just drop the task; else IFileStorage.Delete
//   SearchEntry: ISearchIndex.Remove
//   Lock each task row (FOR UPDATE SKIP LOCKED) while working on it, so a finishing upload
//   cannot take over a file that is just being deleted.
//   success -> delete the task
//   failure -> Attempts++, NotBefore = now + min(1 hour, 30 s * 2^min(Attempts, 7))
