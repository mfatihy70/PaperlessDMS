// Startup of the API.
//   AddControllers (option: SystemTextJsonValidationMetadataProvider, so error keys are camelCase)
//   AddProblemDetails + AddExceptionHandler<ApiExceptionHandler>
//   Swagger "Paperless REST API" v1, include XML comments of REST and Core
//   AddInfrastructure; register the 5 services from Core/Services
//   Pipeline: RequestLoggingMiddleware FIRST, UseExceptionHandler (BadHttpRequestException keeps
//   its status, e.g. 413), UseStatusCodePages, Swagger UI at /swagger (always on, relative URL
//   "v1/swagger.json"), NO HTTPS redirection, MapControllers
//   Apply migrations (Database.MigrateAsync) before serving; fail startup if that fails.
//   End with: public partial class Program { }   (needed by tests)
