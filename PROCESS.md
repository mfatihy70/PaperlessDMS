# What runs when

## 1. Upload a document

```mermaid
flowchart TB
  subgraph f1["ui/src/dashboard.ts"]
    a1["pick(): check type and size"] --> a2["upload(): POST /api/documents"]
  end
  subgraph f2["ui/nginx.conf"]
    b["location /api/: forward to api"]
  end
  subgraph f3["src/Api/Program.cs"]
    c["MapPost: read file into memory"]
  end
  subgraph f4["src/Core/Services.cs : DocumentService"]
    d["Upload(): CheckCategory(), size and PDF check, Clean(title)"]
  end
  subgraph f5["src/Core/Infrastructure.cs"]
    e1["1. MinioStorage.Put()"]
    e3["3. RabbitQueue.Publish(ocr)"]
  end
  subgraph f6["src/Core/Domain.cs"]
    e2["2. DocumentRepository.Add(), Save()"]
  end
  a2 --> b --> c --> d
  d --> e1
  d --> e2
  d --> e3
  e3 -. "queue: ocr" .-> g1

  subgraph f7["Infrastructure.cs, hosted by src/OcrWorker/Program.cs"]
    g1["QueueWorker.ExecuteAsync(), RabbitQueue.Consume()"]
  end
  subgraph f8["src/Core/Services.cs : OcrHandler"]
    h["Handle()"]
  end
  subgraph f9["src/OcrWorker/Program.cs : Tesseract"]
    i["Read(): Run(gs), then Run(tesseract) per page"]
  end
  g1 --> h
  h -- "1. MinioStorage.Get()" --> i
  i -- "2. RabbitQueue.Publish(index)" --> j
  subgraph f10["src/Indexer/Program.cs"]
    j["RabbitQueue.Consume() calls ElasticSearch.Index()"]
  end
  j --> k[("Elasticsearch")]
```

After the POST returns, `upload()` calls `load()` to refresh the table. The workers run in the background.

## 2. Search for text

```mermaid
flowchart TB
  subgraph u["ui/src/dashboard.ts"]
    a["load(): query.next()"] --> b["debounceTime(250), switchMap: GET /search?q="]
    z["docs.set(): table updates"]
  end
  subgraph p["src/Api/Program.cs"]
    c["MapGet search"]
  end
  subgraph s["src/Core/Services.cs"]
    d["DocumentService.Search()"]
  end
  subgraph i["src/Core/Infrastructure.cs"]
    e["1. ElasticSearch.Find(): ids"]
  end
  subgraph r["src/Core/Domain.cs"]
    f["2. DocumentRepository.All()"]
  end
  b --> c --> d
  d --> e
  d --> f
  d -- "3. keep id hits, title and category matches" --> z
```

## 3. Open a result

```mermaid
flowchart LR
  a["dashboard.ts open()"] --> b["detail.ts constructor"]
  b --> c["Program.cs GET {id}: DocumentRepository.Find()"]
  b --> d["Program.cs GET {id}/file: MinioStorage.Get()"]
  b --> e["Program.cs GET {id}/text: ElasticSearch.Text(), every 3 s until found"]
```

## Where errors go
- API: the middleware in `Program.cs` turns exceptions into 400, 503 or 500 and logs them.
- Workers: `Consume()` logs the error and moves the message to `ocr.failed` or `index.failed`.

## Running the tests

Unit tests (no running containers, needs the .NET 10 SDK):

    dotnet test tests

Without a local SDK (PowerShell, macOS, Linux):

    docker run --rm -v "${PWD}:/app" -w /app mcr.microsoft.com/dotnet/sdk:10.0 dotnet test tests

End-to-end (needs bash and curl; on Windows use Git Bash):

    docker compose up --build -d
    # wait until http://localhost/api/documents answers
    bash tests/smoke.sh

## What is tested

| Use case | Unit tests | smoke.sh |
|---|---|---|
| Upload and validation | yes | yes |
| OCR | handoff only (fake OCR) | real Tesseract |
| Indexing | yes (fake HTTP) | yes |
| Full-text and fuzzy search | query and results (fake HTTP) | real matching |
| Update, delete, metadata | yes | yes |
| Categories | create, rename, delete | create, assign, delete |
| Download | no | yes |

Not covered: the Angular UI (check it in the browser) and RabbitMQ failure queues. The automatic summary belongs to Sprint 5 and is not implemented.
