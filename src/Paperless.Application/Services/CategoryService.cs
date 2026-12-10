using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Paperless.Application.Abstractions;
using Paperless.Application.Configuration;
using Paperless.Application.DTOs;
using Paperless.Application.Exceptions;
using Paperless.Application.Mapping;
using Paperless.Domain.Entities;

namespace Paperless.Application.Services;

/// <summary>Verwaltet Kategorien. Eine gelöschte Kategorie entfernt keine Dokumente, sondern nur deren Zuordnung.</summary>
public sealed class CategoryService(IRepository<DocumentCategory> repository, ILogger<CategoryService>? logger = null) : ICategoryService
{
    private readonly ILogger<CategoryService> _logger = logger ?? NullLogger<CategoryService>.Instance;

    public async Task<IEnumerable<CategoryResponseDto>> GetAllAsync()
    {
        _logger.LogDebug("Kategorien werden geladen.");
        var categories = await repository.GetAllAsync();
        return categories.Select(ResponseMapper.ToResponse);
    }

    public async Task<CategoryResponseDto?> GetByIdAsync(int id)
    {
        ValidateId(id);
        var category = await repository.GetByIdAsync(id);
        _logger.LogDebug("Kategorie {CategoryId} gelesen; gefunden: {Found}.", id, category is not null);
        return category is null ? null : ResponseMapper.ToResponse(category);
    }

    public async Task<CategoryResponseDto> CreateAsync(string name, string? description)
    {
        ValidateName(name);
        var category = new DocumentCategory { Name = name.Trim(), Description = description };
        await repository.AddAsync(category);
        await repository.SaveChangesAsync();
        _logger.LogInformation("Kategorie {CategoryId} angelegt.", category.Id);
        return ResponseMapper.ToResponse(category);
    }

    public async Task<bool> UpdateAsync(int id, string name, string? description)
    {
        ValidateId(id);
        ValidateName(name);
        var category = await repository.GetByIdAsync(id);
        if (category is null)
            return false;

        category.Name = name.Trim();
        category.Description = description;
        repository.Update(category);
        await repository.SaveChangesAsync();
        _logger.LogInformation("Kategorie {CategoryId} aktualisiert.", id);
        return true;
    }

    public async Task<bool> DeleteAsync(int id)
    {
        ValidateId(id);
        var category = await repository.GetByIdAsync(id);
        if (category is null)
            return false;

        repository.Delete(category);
        await repository.SaveChangesAsync();
        _logger.LogInformation("Kategorie {CategoryId} gelöscht; ihre Dokumente bleiben erhalten.", id);
        return true;
    }

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > ContentLimits.MaxCategoryNameCharacters)
            throw new ApplicationValidationException("name", $"A category name must contain 1 to {ContentLimits.MaxCategoryNameCharacters} characters and cannot be blank.");
    }

    private static void ValidateId(int id)
    {
        if (id <= 0)
            throw new ApplicationValidationException("id", "The category ID must be a positive integer.");
    }
}
