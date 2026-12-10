using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paperless.Application.Abstractions;
using Paperless.Application.Exceptions;

namespace Paperless.Application.Services;

/// <summary>Erstellt eine Zusammenfassung des gespeicherten OCR-Texts. Ein KI-Fehler verändert weder Original, OCR-Ergebnis noch Suchauftrag.</summary>
public sealed class DocumentSummarization(ISummaryRepository repository, ISummaryGenerator generator, ILogger<DocumentSummarization>? logger = null)
{
    private readonly ILogger<DocumentSummarization> _logger = logger ?? NullLogger<DocumentSummarization>.Instance;

    /// <summary>Versucht einen Auftrag zu übernehmen. false bedeutet vorerst belegt; true erlaubt die Empfangsbestätigung auch bei bereits überholter Arbeit.</summary>
    public async Task<bool> TryProcessAsync(SummarizeDocumentMessage message, CancellationToken cancellationToken)
    {
        using var scope = _logger.BeginScope("Dokument {DocumentId}, Nachricht {MessageId}", message.DocumentId, message.MessageId);
        _logger.LogDebug("Hintergrundauftrag {MessageId} für Dokument {DocumentId} wird geprüft.", message.MessageId, message.DocumentId);
        var outcome = await repository.ClaimAsync(message, cancellationToken);
        if (outcome.Busy) return false;
        if (outcome.Claim is not { } claim) return true;
        SummaryGeneration? result = null;
        string? code = null, error = null;
        var retryable = false;
        try { result = await generator.GenerateAsync(claim.Text, cancellationToken); }
        catch (SummaryException exception)
        {
            code = exception.Code;
            error = exception.Message;
            retryable = exception.Retryable;
        }
        await repository.FinishAsync(claim, result, code, error, retryable, cancellationToken);
        _logger.LogDebug("Hintergrundauftrag {MessageId} hat die Ergebnisprüfung im Repository durchlaufen.", message.MessageId);
        return true;
    }
}
