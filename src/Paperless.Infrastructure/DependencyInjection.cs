// PURPOSE: one extension method AddInfrastructure(IConfiguration) used by REST and Worker.
//   DbContext (Npgsql, migrations history table in schema "public")
//   IRepository<> -> Repository<>, IDocumentRepository -> DocumentRepository
//   IFileStorage -> MinioFileStorage (+ IMinioClient), IMessageQueue -> RabbitMqQueue
//   typed HttpClients: ISearchIndex -> ElasticSearchIndex, ISummaryGenerator -> GeminiSummaryGenerator
//       (Gemini client: no auto redirect, no request logging because of the API key)
//   IOcrEngine -> TesseractOcrEngine
//   options from the sections "Minio", "Processing", "Search", "Ocr", "GenAi"
//   with a few .Validate(...).ValidateOnStart() checks: required values, endpoint format,
//   and the job lease must be longer than storage timeout + OCR/GenAI timeout + 30 s.
