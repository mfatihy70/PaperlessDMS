// [Route("api/documents")]  Background results, status and retries. 404 if the document is missing.
//
//   GET  /{id}/text                  200 | 409 no result yet          DocumentJobService
//   GET  /{id}/processing            200
//   POST /{id}/processing/retry      202 + Location | 409
//   GET  /{id}/indexing              200
//   POST /{id}/indexing/retry        202 | 409
//   GET  /{id}/summary               200 | 409
//   GET  /{id}/summarization         200
//   POST /{id}/summarization/retry   202 | 409
