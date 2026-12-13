# Backend skeleton

The `.cs` files contain only comments that describe what to write. **The solution does not build until they are
implemented**, so keep this on a branch. The old implementation stays available on `main`, for example:

    git show main:src/Paperless.Infrastructure/Ocr/TesseractOcrEngine.cs

Project files, Dockerfiles, appsettings, compose, solution and CI are already adjusted and real.

## Projects

| Project | Contains |
| --- | --- |
| `Paperless.Core` | entities, DTOs, services, interfaces, exceptions |
| `Paperless.Infrastructure` | PostgreSQL, MinIO, RabbitMQ, Elasticsearch, Tesseract, Gemini |
| `Paperless.REST` | HTTP endpoints |
| `Paperless.Worker` | three queue consumers, job recovery, cleanup |

## The one flow to understand

    upload -> DocumentService: MinIO + Postgres (Ocr queued) -> queue "ocr"
      OcrConsumer: file -> text -> Postgres -> queues "indexing" and "summary"
        IndexingConsumer -> Elasticsearch
        SummaryConsumer  -> Gemini -> Postgres

## How the old safety features are kept

| Old | New |
| --- | --- |
| 3 job tables | `JobStatus` columns on `Documents` |
| 3 outbox tables and publisher | `RecoveryService` republishes jobs from their status |
| Leases and row locks | atomic `TryClaimAsync` and JobId check |
| Upload reservation and file cleanup jobs | `CleanupTask` and `CleanupService` |
| Search tombstones and reconciler | `CleanupTask`, JobId filter in search, `RecoveryService` |

All API routes, request fields and response fields are kept, so the UI needs no change.

## What intentionally changes

- The `files status|migrate|verify|purge|cleanup` command and originals stored inside PostgreSQL are gone.
- The database schema is new. Create a fresh migration and run `docker compose down -v` (erases local data).
- Processing state `Processing` and `ReadyForOcr` are no longer reported.
- One worker container replaces worker, indexer and summarizer.
- A crash between saving and publishing is repaired after a few seconds instead of through an outbox.
- A very late Elasticsearch write after a delete can leave a stale entry; search filters it out.

## Order of work

1. Core models, repositories, category and tag CRUD, tests
2. Document upload and download with MinIO
3. RabbitMQ publisher and consumer base class
4. OcrConsumer and RecoveryService
5. Indexing and search
6. Summaries, cleanup, retries, Swagger comments
7. Create the migration, update the root README, compare behaviour with `main`

Create the migration with:

    dotnet ef migrations add Initial -p src/Paperless.Infrastructure -s src/Paperless.REST -o Data/Migrations

This needs the `Microsoft.EntityFrameworkCore.Design` package in `Paperless.REST` too.
