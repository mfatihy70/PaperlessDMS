using Paperless.Application.Abstractions;
using Paperless.Application.Configuration;
using Paperless.Application.DTOs;
using Paperless.Application.Exceptions;

namespace Paperless.Application.Services;

/// <summary>Prüft Suchanfragen und begrenzt die Seitengröße. Treffer des Suchindex werden anschließend gegen aktuelle PostgreSQL-Daten geprüft.</summary>
public sealed class DocumentSearchService(ISearchIndex index, ISearchRepository repository) : IDocumentSearchService
{
    /// <summary>Sucht im abgeleiteten Index und entfernt inzwischen gelöschte oder ersetzte Treffer vor der Antwort.</summary>
    public async Task<DocumentSearchDto> SearchAsync(string query, bool fuzzy, int page, int pageSize, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > ContentLimits.MaxSearchQueryCharacters || query.Any(char.IsControl))
            throw new ApplicationValidationException("q", $"Enter a search phrase of 1 to {ContentLimits.MaxSearchQueryCharacters} characters without control characters.");
        if (pageSize is < 1 or > ContentLimits.MaxSearchPageSize)
            throw new ApplicationValidationException("pageSize", $"Page size must be between 1 and {ContentLimits.MaxSearchPageSize}.");
        if (page < 1 || (long)page * pageSize > ContentLimits.MaxSearchResultWindow)
            throw new ApplicationValidationException("page", "The page must be positive and stay within the first 10,000 indexed matches.");
        var request = new SearchQuery(query.Trim(), fuzzy, page, pageSize);
        var candidates = await index.SearchAsync(request, cancellationToken);
        return await repository.ResolveAsync(request, candidates, cancellationToken);
    }

    public Task<DocumentIndexingDto?> GetIndexingAsync(int id, CancellationToken cancellationToken)
    {
        ValidateId(id);
        return repository.GetAsync(id, cancellationToken);
    }

    public Task<DocumentIndexingDto?> RetryIndexingAsync(int id, CancellationToken cancellationToken)
    {
        ValidateId(id);
        return repository.RetryAsync(id, cancellationToken);
    }

    public Task<SearchReindexDto> ReindexAsync(CancellationToken cancellationToken) => repository.ReindexAsync(null, cancellationToken);

    private static void ValidateId(int id)
    {
        if (id <= 0) throw new ApplicationValidationException("id", "The document ID must be positive.");
    }
}
