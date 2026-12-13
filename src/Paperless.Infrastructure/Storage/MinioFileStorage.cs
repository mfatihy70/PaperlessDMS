// IFileStorage using the MinIO SDK. MinioOptions record at the top:
//   Endpoint (host:port), AccessKey, SecretKey, BucketName, UseSsl, TimeoutSeconds (30)
//
// - accept only keys of the form "documents/" + 32 hex characters
// - Write: create the bucket if missing (tolerate another process creating it at the same time)
// - Read: stop with StorageIntegrityException if the object exceeds 25 MiB or is missing
// - Delete: also remove incomplete uploads; missing object or bucket = success
// - every call has a timeout; SDK/network errors -> StorageUnavailableException
// - log operation and key, never credentials
