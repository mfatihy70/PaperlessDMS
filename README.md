# Paperless (sprints 1-4)
    docker compose up --build     # UI http://localhost/  API http://localhost:8081/api/documents
    dotnet test tests             # unit tests, no containers needed

Flow: UI -> API -> MinIO + PostgreSQL -> queue "ocr" -> OcrWorker -> queue "index" -> Indexer -> Elasticsearch

- src/Core: entities, repository, services, exceptions, MinIO/RabbitMQ/Elasticsearch adapters
- src/Api, src/OcrWorker, src/Indexer: the three applications
- Additional use case: document categories (Category entity)
- Process diagrams and tests: PROCESS.md
- Failed jobs end up in the queues "ocr.failed" / "index.failed" (http://localhost:15672)
