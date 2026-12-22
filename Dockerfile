# One Dockerfile for every service; docker-compose picks the stage with "target"
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app
# Project files first, so the NuGet restore layer stays cached
COPY src/Core/*.csproj src/Core/
COPY src/Api/*.csproj src/Api/
COPY src/OcrWorker/*.csproj src/OcrWorker/
COPY src/Indexer/*.csproj src/Indexer/
RUN for p in Api OcrWorker Indexer; do dotnet restore src/$p; done
COPY src src
RUN for p in Api OcrWorker Indexer; do dotnet publish src/$p -c Release --no-restore -o /out/$p; done

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

FROM runtime AS api
COPY --from=build /out/Api .
USER app
ENTRYPOINT ["dotnet", "Api.dll"]

FROM runtime AS indexer
COPY --from=build /out/Indexer .
USER app
ENTRYPOINT ["dotnet", "Indexer.dll"]

FROM runtime AS ocr
RUN apt-get update && apt-get install -y --no-install-recommends ghostscript tesseract-ocr tesseract-ocr-eng tesseract-ocr-deu && rm -rf /var/lib/apt/lists/*
COPY --from=build /out/OcrWorker .
USER app
ENTRYPOINT ["dotnet", "OcrWorker.dll"]

FROM node:24-alpine AS ui-build
WORKDIR /ui
COPY ui/package.json .
RUN npm install --no-audit --no-fund
COPY ui .
RUN npm run build

FROM nginx:1.28-alpine AS ui
COPY ui/nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=ui-build /ui/dist/ui/browser /usr/share/nginx/html
