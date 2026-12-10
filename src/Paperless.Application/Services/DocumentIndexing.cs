using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paperless.Application.Abstractions;
using Paperless.Application.Exceptions;

namespace Paperless.Application.Services;

/// <summary>Überträgt einen aktuellen Datenstand in den Suchindex. Überholte Aufträge werden verworfen; PostgreSQL bleibt die maßgebliche Datenquelle.</summary>
public sealed class DocumentIndexing(ISearchRepository repository, ISearchIndex index, ILogger<DocumentIndexing>? logger = null)
{
    private readonly ILogger<DocumentIndexing> _logger = logger ?? NullLogger<DocumentIndexing>.Instance;

    /// <summary>Versucht einen Auftrag zu übernehmen. false bedeutet vorerst belegt; true erlaubt die Empfangsbestätigung auch bei bereits überholter Arbeit.</summary>
    public async Task<bool> TryProcessAsync(IndexDocumentMessage message, CancellationToken cancellationToken)
    {
        using var scope = _logger.BeginScope("Dokument {DocumentId}, Nachricht {MessageId}", message.DocumentId, message.MessageId);
        _logger.LogDebug("Hintergrundauftrag {MessageId} für Dokument {DocumentId} wird geprüft.", message.MessageId, message.DocumentId);
        var result = await repository.ClaimAsync(message, cancellationToken);
        if (result.Busy) return false;
        if (result.Claim is not { } claim) return true;
        string? code = null;
        string? error = null;
        var retryable = false;
        try { await index.WriteAsync(claim.Document, cancellationToken); }
        catch (SearchException exception)
        {
            code = exception.Code;
            error = exception.Message;
            retryable = exception.Retryable;
        }
        await repository.FinishAsync(claim, code, error, retryable, cancellationToken);
        _logger.LogDebug("Hintergrundauftrag {MessageId} hat die Ergebnisprüfung im Repository durchlaufen.", message.MessageId);
        return true;
    }
}
