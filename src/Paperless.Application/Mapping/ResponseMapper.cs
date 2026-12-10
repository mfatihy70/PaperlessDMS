using Paperless.Application.DTOs;
using Paperless.Domain.Entities;
using Riok.Mapperly.Abstractions;

namespace Paperless.Application.Mapping;

/// <summary>Beschreibt die Zuordnung zu API-Antworten. Mapperly erzeugt den Kopiercode beim Build; technische Felder ohne DTO-Eigenschaft werden nicht ausgegeben.</summary>
[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class ResponseMapper
{
    [MapProperty(nameof(Document.Category) + "." + nameof(DocumentCategory.Name), nameof(DocumentResponseDto.CategoryName))]
    [MapPropertyFromSource(nameof(DocumentResponseDto.HasFile), Use = nameof(HasStoredFile))]
    public static partial DocumentResponseDto ToResponse(Document document);

    public static partial CategoryResponseDto ToResponse(DocumentCategory category);

    public static partial TagResponseDto ToResponse(Tag tag);

    [MapProperty(nameof(Document.FileContent), nameof(DocumentFileDto.Content))]
    public static partial DocumentFileDto ToFile(Document document);

    // Übersichtsabfragen laden keine Dateibytes und liefern stattdessen HasFile. Bereits geladene alte Originale werden ebenfalls erkannt.
    private static bool HasStoredFile(Document document) =>
        document.HasFile || document.StorageKey is not null || document.FileContent is { Length: > 0 };
}
