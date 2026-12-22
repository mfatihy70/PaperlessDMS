# Paperless (sprints 1-4)
    docker compose up --build     # UI http://localhost/  API http://localhost:8081/api/documents
    dotnet test tests             # unit tests, no containers needed

Flow: UI -> API -> MinIO + PostgreSQL -> queue "ocr" -> OcrWorker -> queue "index" -> Indexer -> Elasticsearch

- src/Core: entities, repository, services, exceptions, MinIO/RabbitMQ/Elasticsearch adapters
- src/Api, src/OcrWorker, src/Indexer: the three applications
- Additional use case: document categories (Category entity)
- Process diagrams and tests: PROCESS.md
- Failed jobs end up in the queues "ocr.failed" / "index.failed" (http://localhost:15672)


```mermaid
sequenceDiagram
    actor U as Browser
    participant A as REST API
    participant M as MinIO
    participant DB as PostgreSQL
    participant Q as RabbitMQ
    participant O as OCR worker
    participant I as Indexer
    participant E as Elasticsearch

    Note over U,E: Upload a file
    U->>A: POST /api/documents (PDF)
    A->>M: store PDF
    A->>DB: save metadata
    A->>Q: OcrJob into queue "ocr"
    A-->>U: 201 Created (OCR still pending)
    Q->>O: deliver OcrJob
    O->>M: download PDF
    O->>O: Ghostscript + Tesseract
    O->>Q: IndexJob (text) into queue "index"
    Q->>I: deliver IndexJob
    I->>E: index file name and text

    Note over U,E: Search for text inside a file
    U->>A: GET /api/documents/search?q=hello (250 ms after typing)
    A->>E: full-text and fuzzy query
    E-->>A: matching document ids
    A->>DB: load documents, add title and category matches
    A-->>U: result list
```