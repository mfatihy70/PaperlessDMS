// [Route("api/documents")]  Thin: call a service, choose the status code. Ids use [Range(1, int.MaxValue)].
// Add <summary> and [ProducesResponseType] to every action (Swagger).
//
//   GET    /                 200 list                               DocumentService
//   GET    /{id}             200 | 404
//   POST   /                 multipart: file (required, else 400), categoryId?  -> 201 + Location
//   PUT    /{id}             multipart: file?, categoryId?  -> 204 | 404
//   DELETE /{id}             204 | 404
//   GET    /{id}/file        file download with content type and name | 404
//   GET    /{id}/tags        200 | 404                              TagService
//   PUT    /{id}/tags        body AssignTagsRequest -> 200 | 404
//
// POST and PUT: [Consumes("multipart/form-data")], [RequestSizeLimit(Limits.MaxRequestBytes)].
// The controller opens and disposes the upload stream.
