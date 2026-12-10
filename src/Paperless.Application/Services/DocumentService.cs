using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Net.Http.Headers;
using Paperless.Application.Configuration;
using Paperless.Application.Abstractions;
using Paperless.Application.DTOs;
using Paperless.Application.Exceptions;
using Paperless.Application.Mapping;
using Paperless.Application.Storage;
using Paperless.Domain.Entities;

namespace Paperless.Application.Services;

/// <summary>Prüft Dokumenteingaben und koordiniert Originaldatei, Metadaten und nachgelagerte Verarbeitung.</summary>
public sealed class DocumentService : IDocumentService
{
    /// <summary>Bestehende Uploadgrenze; die gemeinsame Begründung steht bei ContentLimits.MaxOriginalBytes.</summary>
    public const long MaxDocumentSizeBytes = ContentLimits.MaxOriginalBytes;

    private readonly IDocumentRepository _docRepo;
    private readonly IRepository<DocumentCategory> _categoryRepo;
    private readonly IFileStorage _fileStorage;
    private readonly ILogger<DocumentService> _logger;

    public DocumentService(IDocumentRepository docRepo, IRepository<DocumentCategory> categoryRepo, IFileStorage fileStorage, ILogger<DocumentService>? logger = null)
    {
        _docRepo = docRepo;
        _categoryRepo = categoryRepo;
        _fileStorage = fileStorage;
        _logger = logger ?? NullLogger<DocumentService>.Instance;
    }

    public async Task<IEnumerable<DocumentResponseDto>> GetAllDocumentsAsync()
    {
        _logger.LogDebug("Dokumentübersicht wird geladen.");
        var documents = await _docRepo.GetAllWithCategoriesAsync();
        return documents.Select(ResponseMapper.ToResponse);
    }

    public async Task<DocumentResponseDto?> GetDocumentByIdAsync(int id)
    {
        ValidateId(id);
        var document = await _docRepo.GetByIdWithCategoryAsync(id);
        _logger.LogDebug("Metadaten für Dokument {DocumentId} gelesen; gefunden: {Found}.", id, document is not null);
        return document is null ? null : ResponseMapper.ToResponse(document);
    }

    /// <summary>Prüft das Original durch erneutes Lesen aus MinIO. Erst danach werden Metadaten und OCR-Auftrag gemeinsam gespeichert.</summary>
    public async Task<DocumentResponseDto> CreateDocumentAsync(
        DocumentUpload file,
        int? categoryId,
        CancellationToken cancellationToken)
    {
        _logger.LogDebug("Dokument-Upload wird geprüft; angekündigte Größe {SizeBytes} Bytes.", file.Length);
        await ValidateCategoryAsync(categoryId);
        var uploadedFile = await ReadUploadAsync(file, cancellationToken);
        var storedFile = await StoreVerifiedAsync(uploadedFile, cancellationToken);
        var title = Path.GetFileNameWithoutExtension(uploadedFile.FileName);
        if (string.IsNullOrWhiteSpace(title))
            title = uploadedFile.FileName;

        var document = new Document
        {
            Title = title.Length > ContentLimits.MaxDocumentNameCharacters ? title[..ContentLimits.MaxDocumentNameCharacters] : title,
            FileName = uploadedFile.FileName,
            ContentType = uploadedFile.ContentType,
            FileSizeBytes = uploadedFile.Content.Length,
            StorageKey = storedFile.Key,
            FileSha256 = storedFile.Sha256,
            CategoryId = categoryId,
            CreatedAt = DateTime.UtcNow
        };

        await _docRepo.AddAsync(document);
        await _docRepo.SaveFileChangesAsync(storedFile.Key, null, cancellationToken);

        _logger.LogInformation("Dokument {DocumentId} gespeichert; {SizeBytes} Bytes, OCR-Auftrag ebenfalls gespeichert.", document.Id, document.FileSizeBytes);
        var created = await _docRepo.GetByIdWithCategoryAsync(document.Id);
        return ResponseMapper.ToResponse(created ?? throw new InvalidOperationException("The saved document could not be loaded."));
    }

    /// <summary>Prüft Größe und Prüfsumme vor dem Download. Eine behaltene, ebenfalls geprüfte Datenbankkopie kann einen MinIO-Ausfall überbrücken.</summary>
    public async Task<DocumentFileDto?> GetDocumentFileAsync(int id, CancellationToken cancellationToken = default)
    {
        ValidateId(id);
        var document = await _docRepo.GetByIdAsync(id);
        if (document is null)
            return null;

        if (document.StorageKey is not null)
        {
            try
            {
                var content = await _fileStorage.ReadAsync(document.StorageKey, cancellationToken);
                FileIntegrity.Verify(content, document.FileSha256, document.FileSizeBytes);
                _logger.LogDebug("Original für Dokument {DocumentId} aus MinIO gelesen und geprüft.", id);
                return new DocumentFileDto(document.FileName, document.ContentType, content);
            }
            catch (Exception exception) when (
                exception is FileStorageUnavailableException or FileStorageIntegrityException &&
                document.FileContent is { Length: > 0 })
            {
                // Die alte Kopie wird erst durch einen ausdrücklichen Wartungsbefehl entfernt und steht bis dahin als geprüfte Reserve bereit.
                FileIntegrity.Verify(document.FileContent, document.FileSha256, document.FileSizeBytes);
                _logger.LogWarning("Original für Dokument {DocumentId} wird aus der geprüften alten Datenbankkopie geliefert ({FailureType}).", id, exception.GetType().Name);
                return ResponseMapper.ToFile(document);
            }
        }

        _logger.LogDebug("Download für Dokument {DocumentId}: alte Datenbankkopie vorhanden: {HasLegacyCopy}.", id, document.FileContent is { Length: > 0 });
        return document.FileContent is { Length: > 0 } ? ResponseMapper.ToFile(document) : null;
    }

    /// <summary>Speichert einen Dateiaustausch unter neuem Schlüssel. Alte Ergebnisse werden ungültig, manuelle Tags bleiben erhalten; die alte Datei wird erst danach entfernt.</summary>
    public async Task<bool> UpdateDocumentAsync(
        int id,
        DocumentUpload? file,
        int? categoryId,
        CancellationToken cancellationToken)
    {
        ValidateId(id);
        var document = await _docRepo.GetByIdAsync(id);
        if (document is null)
            return false;

        await ValidateCategoryAsync(categoryId);
        var uploadedFile = file is null
            ? null
            : await ReadUploadAsync(file, cancellationToken);
        string? uploadedKey = null;
        var previousKey = document.StorageKey;

        if (uploadedFile is not null)
        {
            var storedFile = await StoreVerifiedAsync(uploadedFile, cancellationToken);
            uploadedKey = storedFile.Key;
            var title = Path.GetFileNameWithoutExtension(uploadedFile.FileName);
            document.Title = string.IsNullOrWhiteSpace(title)
                ? uploadedFile.FileName
                : title.Length > ContentLimits.MaxDocumentNameCharacters ? title[..ContentLimits.MaxDocumentNameCharacters] : title;
            document.FileName = uploadedFile.FileName;
            document.ContentType = uploadedFile.ContentType;
            document.FileSizeBytes = uploadedFile.Content.Length;
            document.StorageKey = storedFile.Key;
            document.FileSha256 = storedFile.Sha256;
            document.FileContent = null;
        }

        document.CategoryId = categoryId;
        _docRepo.Update(document);
        await _docRepo.SaveFileChangesAsync(uploadedKey, uploadedKey is null ? null : previousKey, cancellationToken);
        if (uploadedKey is not null)
            await TryDeleteRetiredAsync(previousKey);
        _logger.LogInformation("Dokument {DocumentId} aktualisiert; Original ersetzt: {OriginalReplaced}, Kategorie zugeordnet: {HasCategory}.", id, uploadedKey is not null, categoryId.HasValue);
        return true;
    }

    /// <summary>Löscht das Dokument und merkt die Dateientfernung dauerhaft vor. Ein Ausfall des Dateispeichers verliert den Löschauftrag nicht.</summary>
    public async Task<bool> DeleteDocumentAsync(int id, CancellationToken cancellationToken = default)
    {
        ValidateId(id);
        var document = await _docRepo.GetByIdAsync(id);
        if (document is null)
            return false;

        _docRepo.Delete(document);
        await _docRepo.SaveFileChangesAsync(null, document.StorageKey, cancellationToken);
        await TryDeleteRetiredAsync(document.StorageKey);
        _logger.LogInformation("Dokument {DocumentId} gelöscht; Entfernung des Originals ist dauerhaft vorgemerkt.", id);
        return true;
    }

    /// <summary>Schreibt ein neues Original und vergleicht die zurückgelesenen Bytes. Nicht aktivierte Uploads kann die spätere Bereinigung entfernen.</summary>
    private async Task<(string Key, string Sha256)> StoreVerifiedAsync(
        UploadedDocumentFile file, CancellationToken cancellationToken)
    {
        var sha256 = FileIntegrity.Sha256(file.Content);
        var key = await _docRepo.BeginFileUploadAsync(cancellationToken);
        await _fileStorage.WriteAsync(key, file.Content, file.ContentType, cancellationToken);
        var stored = await _fileStorage.ReadAsync(key, cancellationToken);
        FileIntegrity.Verify(stored, sha256, file.Content.LongLength);
        _logger.LogDebug("Neues Original {ObjectKey} nach dem Speichern erneut gelesen und geprüft.", key);
        return (key, sha256);
    }

    private async Task TryDeleteRetiredAsync(string? key)
    {
        if (key is null)
            return;
        try
        {
            // Das Löschen ist schon vorgemerkt. Ein abgebrochener HTTP-Aufruf darf diesen Auftrag nicht verlieren.
            await _fileStorage.DeleteAsync(key, CancellationToken.None);
        }
        catch (Exception exception) when (exception is FileStorageUnavailableException or FileStorageIntegrityException)
        {
            _logger.LogWarning("Altes Original {ObjectKey} konnte noch nicht entfernt werden ({FailureType}); die vorgemerkte Bereinigung versucht es später erneut.", key, exception.GetType().Name);
        }
    }

    private async Task ValidateCategoryAsync(int? categoryId)
    {
        if (categoryId.HasValue &&
            (categoryId.Value <= 0 || await _categoryRepo.GetByIdAsync(categoryId.Value) is null))
        {
            throw new ApplicationValidationException("categoryId", "Choose an existing category or leave the document unassigned.");
        }
    }

    /// <summary>Liest begrenzt und prüft auch die tatsächlich empfangene Größe, da die vom Aufrufer angegebene Länge nicht verlässlich sein muss.</summary>
    private static async Task<UploadedDocumentFile> ReadUploadAsync(
        DocumentUpload file,
        CancellationToken cancellationToken)
    {
        if (file.Length <= 0)
            throw new ApplicationValidationException("file", "The selected file is empty.");
        if (file.Length > MaxDocumentSizeBytes)
            throw new ApplicationValidationException("file", $"File exceeds the {MaxDocumentSizeBytes}-byte limit.");

        if (string.IsNullOrWhiteSpace(file.FileName))
            throw new ApplicationValidationException("file", "The uploaded file must have a name.");

        var fileName = Path.GetFileName(file.FileName.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(fileName))
            throw new ApplicationValidationException("file", "The uploaded file must have a name.");
        if (fileName.Length > ContentLimits.MaxDocumentNameCharacters)
            throw new ApplicationValidationException("file", $"File name cannot exceed {ContentLimits.MaxDocumentNameCharacters} characters.");
        if (fileName.Any(char.IsControl))
            throw new ApplicationValidationException("file", "File name contains invalid characters.");

        if (file.Content is null || !file.Content.CanRead)
            throw new ApplicationValidationException("file", "The uploaded file cannot be read.");

        await using var memory = new MemoryStream((int)file.Length);
        var buffer = new byte[ContentLimits.StreamBufferBytes];
        int bytesRead;
        while ((bytesRead = await file.Content.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (memory.Length + bytesRead > MaxDocumentSizeBytes)
                throw new ApplicationValidationException("file", $"File exceeds the {MaxDocumentSizeBytes}-byte limit.");

            await memory.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
        }

        if (memory.Length == 0)
            throw new ApplicationValidationException("file", "The selected file is empty.");

        var contentType = MediaTypeHeaderValue.TryParse(file.ContentType, out var mediaType)
            ? mediaType.MediaType ?? "application/octet-stream"
            : "application/octet-stream";

        return new UploadedDocumentFile(fileName, contentType, memory.ToArray());
    }

    private sealed record UploadedDocumentFile(string FileName, string ContentType, byte[] Content);

    private static void ValidateId(int id)
    {
        if (id <= 0)
            throw new ApplicationValidationException("id", "The document ID must be a positive integer.");
    }
}
