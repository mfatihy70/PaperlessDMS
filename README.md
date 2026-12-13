# Compact backend proposal

Placeholders only: every file contains comments describing what to write.
This folder is not part of `Paperless.slnx`, so the current app, build and CI are unaffected.

## Four projects

```
Paperless.REST ──┐
                 ├──> Paperless.Infrastructure ──> Paperless.Core
Paperless.Worker ┘        (REST and Worker also use Core directly)
```

| Project | Question it answers |
| --- | --- |
| Core | What does the app do? (entities, DTOs, services, interfaces) |
| Infrastructure | How do we talk to Postgres, MinIO, RabbitMQ, Elasticsearch, Tesseract, Gemini? |
| REST | Which HTTP endpoints exist? |
| Worker | What happens in the background? |

## The one flow to understand

```
POST /api/documents
  DocumentService: MinIO -> Postgres (Pending) -> queue "ocr"
    OcrConsumer: read file -> OCR -> Postgres (OcrDone) -> queues "indexing" and "summary"
      IndexingConsumer: Elasticsearch
      SummaryConsumer:  Gemini -> Postgres
```

## Rules that keep it small

1. Controllers only call services. Services only use interfaces.
2. One `Document` table instead of separate job, text, summary and outbox tables.
3. One Worker process with three consumers.
4. Retry = requeue once, then dead-letter queue. `POST /{id}/retry` restarts by hand.
5. Add a class only when a sprint requirement needs it.

## What you give up (decide as a team)

| Removed | Consequence |
| --- | --- |
| Outbox | If RabbitMQ is down during upload, the document is Failed until retried. A crash between save and publish leaves it Pending; retry fixes it. |
| Leases and job tables | A message may be processed twice; the result is just overwritten. Very close concurrent replacements are not fully protected. |
| SHA-256 verification, cleanup jobs | A failed delete can leave an unused file in MinIO. |
| Search reconciler and reindex | A lost Elasticsearch volume needs a retry per document. |
| Legacy file migration (`files` command) | Old data is not carried over. |
| processing, indexing, summarization and summary endpoints | Status and summary are part of `DocumentDto`. |

## Where the old code goes

| Old | New |
| --- | --- |
| Domain + Application | Core |
| DocumentService, DocumentSearchService, DocumentProcessingService | DocumentService |
| DocumentPreparation, PreparationWorker | OcrConsumer |
| DocumentIndexing, SearchIndexWorker | IndexingConsumer |
| DocumentSummarization, SummaryWorker | SummaryConsumer |
| RabbitConsumerWorker, RabbitTransport | QueueConsumer, Queues, RabbitMqQueue |
| 9 controllers | 3 controllers |
| 3 exception handlers | ApiExceptionHandler |
| RequestLoggingMiddleware | UseHttpLogging |

## Suggested order (app should run after each step)

1. Models, repositories, CRUD services and controllers, tests (Sprint 1)
2. MinIO storage and file upload
3. RabbitMQ publisher and QueueConsumer (Sprint 3)
4. OcrConsumer (Sprint 4)
5. IndexingConsumer and search (Sprint 4)
6. SummaryConsumer (Sprint 5)
7. Switch over: delete old `src/` backend projects and tests, move these in, then update
   `Paperless.slnx`, `docker-compose.yml`, `.github/workflows/ci-cd.yml` and the root README.
   Create a fresh migration and run `docker compose down -v` (this erases local data).

The UI in `src/Paperless.UI` stays as it is: the endpoints and fields it uses are kept.
