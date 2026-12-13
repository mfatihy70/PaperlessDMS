//   invalid id -> InputValidationException (status, retry, text)
//   text/summary before completion -> ConflictException
//   retry allowed only from None/Failed
//   JobStatus.Fail: retryable -> RetryScheduled, after 3 attempts -> Failed; Queue() gives a new JobId
