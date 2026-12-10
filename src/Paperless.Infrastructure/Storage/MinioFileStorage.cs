using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Minio;
using Minio.DataModel.Args;
using Minio.Exceptions;
using Paperless.Application.Abstractions;
using Paperless.Application.Exceptions;
using Paperless.Application.Services;
using Paperless.Application.Configuration;

namespace Paperless.Infrastructure.Storage;

/// <summary>Speichert Originale unter zufälligen technischen Schlüsseln. Zugriffe haben Zeit- und Größengrenzen; Dateiinhalte werden nicht protokolliert.</summary>
public sealed class MinioFileStorage(
    IMinioClient client,
    IOptions<MinioStorageOptions> options,
    ILogger<MinioFileStorage> logger) : IFileStorage
{
    /// <summary>Fester Namensraum für Originale; anschließend folgt ausschließlich eine zufällige GUID, nie der fremde Dateiname.</summary>
    internal const string ObjectKeyPrefix = "documents/";
    /// <summary>Eine GUID im Format N enthält genau 32 Hexadezimalzeichen.</summary>
    private const int GuidHexCharacters = 32;
    private readonly MinioStorageOptions _options = options.Value;

    public async Task WriteAsync(string objectKey, byte[] content, string contentType, CancellationToken cancellationToken)
    {
        ValidateKey(objectKey);
        if (content.LongLength is <= 0 or > DocumentService.MaxDocumentSizeBytes)
            throw new FileStorageIntegrityException("The original has an unsupported stored size.");
        await ExecuteAsync("write", objectKey, async token =>
        {
            var bucket = new BucketExistsArgs().WithBucket(_options.BucketName);
            if (!await client.BucketExistsAsync(bucket, token))
            {
                try
                {
                    await client.MakeBucketAsync(new MakeBucketArgs().WithBucket(_options.BucketName), token);
                }
                catch (MinioException)
                {
                    // Ein anderer API-Prozess kann den Speicherbereich gleichzeitig angelegt haben.
                    if (!await client.BucketExistsAsync(bucket, token))
                        throw;
                }
            }

            await using var stream = new MemoryStream(content, writable: false);
            await client.PutObjectAsync(new PutObjectArgs().WithBucket(_options.BucketName).WithObject(objectKey)
                .WithStreamData(stream).WithObjectSize(content.LongLength).WithContentType(contentType), token);
        }, cancellationToken);
        logger.LogInformation("Original {ObjectKey} in MinIO gespeichert; {Size} Bytes.", objectKey, content.LongLength);
    }

    public async Task<byte[]> ReadAsync(string objectKey, CancellationToken cancellationToken)
    {
        ValidateKey(objectKey);
        await using var content = new MemoryStream();
        await ExecuteAsync("read", objectKey, async token =>
        {
            await client.GetObjectAsync(new GetObjectArgs().WithBucket(_options.BucketName).WithObject(objectKey)
                .WithCallbackStream(async (stream, callbackToken) =>
                {
                    var buffer = new byte[ContentLimits.StreamBufferBytes];
                    int count;
                    while ((count = await stream.ReadAsync(buffer, callbackToken)) > 0)
                    {
                        if (content.Length + count > DocumentService.MaxDocumentSizeBytes)
                            throw new FileStorageIntegrityException("The stored original exceeds the supported file size.");
                        await content.WriteAsync(buffer.AsMemory(0, count), callbackToken);
                    }
                }), token);
        }, cancellationToken);
        logger.LogDebug("Original {ObjectKey} aus MinIO gelesen; {SizeBytes} Bytes.", objectKey, content.Length);
        return content.ToArray();
    }

    public async Task DeleteAsync(string objectKey, CancellationToken cancellationToken)
    {
        ValidateKey(objectKey);
        await ExecuteAsync("delete", objectKey, async token =>
        {
            await client.RemoveIncompleteUploadAsync(new RemoveIncompleteUploadArgs()
                .WithBucket(_options.BucketName).WithObject(objectKey), token);
            await client.RemoveObjectAsync(new RemoveObjectArgs().WithBucket(_options.BucketName).WithObject(objectKey), token);
        }, cancellationToken);
        logger.LogInformation("Nicht mehr benötigtes Original {ObjectKey} aus MinIO entfernt.", objectKey);
    }

    private async Task ExecuteAsync(string operation, string key, Func<CancellationToken, Task> action,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.TimeoutSeconds));
        try
        {
            await action(timeout.Token);
        }
        catch (ObjectNotFoundException exception)
        {
            if (operation == "delete")
                return;
            logger.LogError("Referenziertes Original {ObjectKey} fehlt in MinIO.", key);
            throw new FileStorageIntegrityException("The original referenced by this document is missing from file storage.", exception);
        }
        catch (BucketNotFoundException) when (operation == "delete")
        {
            // Ein fehlender Speicherbereich enthält weder das alte Original noch unvollständige Uploadreste.
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is MinioException or HttpRequestException or IOException or OperationCanceledException)
        {
            logger.LogError("Dateispeicher-Zugriff {Operation} für {ObjectKey} fehlgeschlagen ({FailureType}).", operation, key, exception.GetType().Name);
            throw new FileStorageUnavailableException("File storage is currently unavailable. Please try again later.", exception);
        }
    }

    private static void ValidateKey(string key)
    {
        if (!key.StartsWith(ObjectKeyPrefix, StringComparison.Ordinal) || key.Length != ObjectKeyPrefix.Length + GuidHexCharacters ||
            !Guid.TryParseExact(key[ObjectKeyPrefix.Length..], "N", out _))
            throw new FileStorageIntegrityException("The document has an invalid file storage reference.");
    }
}
