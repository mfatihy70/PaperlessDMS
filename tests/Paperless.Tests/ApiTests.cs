// WebApplicationFactory without a real database.
//   exception handler: each exception type -> expected status; unknown -> not handled
//   request logging: no query text or exception message in logs; client cancel is not an error
//   Swagger: every endpoint, response code and DTO field is described; UI and assets load
//   malformed request -> 400 validation problem
