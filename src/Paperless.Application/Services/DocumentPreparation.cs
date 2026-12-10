using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paperless.Application.Abstractions;
using Paperless.Application.Exceptions;
using Paperless.Application.Storage;

namespace Paperless.Application.Services;

/// <summary>Verifiziert die aktuelle Originaldatei und liest ihren Text. Status, Ergebnis und Folgeaufträge werden erst gemeinsam im Repository gespeichert.</summary>
public sealed class DocumentPreparation(IProcessingRepository repository, IFileStorage storage, IOcrEngine ocr, ILogger<DocumentPreparation>? logger = null)
{
    private readonly ILogger<DocumentPreparation> _logger = logger ?? NullLogger<DocumentPreparation>.Instance;

    // Ein belegter Auftrag bleibt unbestätigt: Ein anderer Worker besitzt noch die befristete Bearbeitungsfreigabe.
    /// <summary>Versucht einen Auftrag zu übernehmen. false bedeutet vorerst belegt; true erlaubt die Empfangsbestätigung auch bei bereits überholter Arbeit.</summary>
    public async Task<bool> TryProcessAsync(PrepareDocumentMessage message, CancellationToken cancellationToken)
    {
        using var scope = _logger.BeginScope("Dokument {DocumentId}, Nachricht {MessageId}", message.DocumentId, message.MessageId);
        _logger.LogDebug("Hintergrundauftrag {MessageId} für Dokument {DocumentId} wird geprüft.", message.MessageId, message.DocumentId);
        var result = await repository.ClaimAsync(message, cancellationToken);
        if (result.Busy) return false;
        if (result.Claim is not { } claim) return true; // Gelöscht, ersetzt oder bereits abgeschlossen.

        string? errorCode = null;
        string? error = null;
        var retryable = false;
        OcrExtraction? extraction = null;
        try
        {
            var original = await storage.ReadAsync(message.StorageKey, cancellationToken);
            FileIntegrity.Verify(original, claim.FileSha256, claim.FileSizeBytes);
            if (!await repository.StartOcrAsync(claim, cancellationToken)) return true;
            _logger.LogDebug("Original für Dokument {DocumentId} geprüft; Texterkennung beginnt.", message.DocumentId);
            extraction = await ocr.ExtractAsync(original, cancellationToken);
        }
        catch (FileStorageUnavailableException)
        {
            errorCode = "StorageUnavailable";
            error = "The original file store is unavailable. Preparation will be retried within the configured attempt limit.";
            retryable = true;
        }
        catch (FileStorageIntegrityException)
        {
            errorCode = "IntegrityCheckFailed";
            error = "The original is missing or its size or SHA-256 does not match the stored metadata.";
        }
        catch (OcrException exception)
        {
            errorCode = exception.Code;
            error = exception.Message;
            retryable = exception.Retryable;
        }
        await repository.FinishAsync(claim, extraction, errorCode, error, retryable, cancellationToken);
        _logger.LogDebug("Hintergrundauftrag {MessageId} hat die Ergebnisprüfung im Repository durchlaufen.", message.MessageId);
        return true;
    }
}
