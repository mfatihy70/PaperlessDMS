using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Paperless.Application.Abstractions;
using Paperless.Application.Exceptions;
using Paperless.Domain.Entities;
using Paperless.Infrastructure.Persistence;

namespace Paperless.Infrastructure.Repositories;

/// <summary>Speichert wiederverwendbare Tags und deren Dokumentzuordnungen. Die Datenbank verhindert doppelte normalisierte Namen auch bei gleichzeitigen Anfragen.</summary>
public sealed class TagRepository(IDbContextFactory<PaperlessDbContext> factory, ILogger<TagRepository>? logger = null) : ITagRepository
{
    private readonly ILogger<TagRepository> _logger = logger ?? NullLogger<TagRepository>.Instance;

    public async Task<IReadOnlyList<Tag>> ListAsync(CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        return await context.Tags.AsNoTracking().OrderBy(tag => tag.Name).ThenBy(tag => tag.Id).ToListAsync(ct);
    }
    public async Task<Tag?> GetAsync(int id, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        return await context.Tags.AsNoTracking().SingleOrDefaultAsync(tag => tag.Id == id, ct);
    }
    public async Task<Tag> CreateAsync(Tag tag, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        context.Tags.Add(tag);
        await SaveAsync(context, ct);
        _logger.LogInformation("Tag {TagId} angelegt.", tag.Id);
        return tag;
    }
    public async Task<bool> UpdateAsync(Tag tag, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        var existing = await context.Tags.SingleOrDefaultAsync(row => row.Id == tag.Id, ct);
        if (existing is null) return false;
        existing.Name = tag.Name;
        existing.NormalizedName = tag.NormalizedName;
        existing.Description = tag.Description;
        await SaveAsync(context, ct);
        _logger.LogInformation("Tag {TagId} aktualisiert; bestehende Zuordnungen bleiben erhalten.", tag.Id);
        return true;
    }
    public async Task<bool> DeleteAsync(int id, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        var deleted = await context.Tags.Where(tag => tag.Id == id).ExecuteDeleteAsync(ct) > 0;
        _logger.LogInformation("Löschen von Tag {TagId} abgeschlossen; gefunden: {Found}. Dokumente bleiben erhalten.", id, deleted);
        return deleted;
    }
    public async Task<IReadOnlyList<Tag>?> GetDocumentTagsAsync(int documentId, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        // Eine Abfrage unterscheidet auch bei gleichzeitiger Löschung zwischen fehlendem Dokument und leerer Tagliste.
        var row = await context.Documents.Where(doc => doc.Id == documentId).Select(doc => new
        {
            Tags = (from link in context.DocumentTags
                    join tag in context.Tags on link.TagId equals tag.Id
                    where link.DocumentId == doc.Id
                    orderby tag.Name, tag.Id
                    select tag).ToList()
        }).SingleOrDefaultAsync(ct);
        return row?.Tags;
    }
    /// <summary>Sperrt zuerst das Dokument und danach die ausgewählten Tags. Die neue Zuordnung wird vollständig gespeichert oder vollständig verworfen.</summary>
    public async Task<IReadOnlyList<Tag>?> SetDocumentTagsAsync(int documentId, IReadOnlyList<int> tagIds, CancellationToken ct)
    {
        await using var context = await factory.CreateDbContextAsync(ct);
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await context.Database.ExecuteSqlInterpolatedAsync($"SELECT \"Id\" FROM public.\"Documents\" WHERE \"Id\" = {documentId} FOR UPDATE", ct);
        if (!await context.Documents.AnyAsync(doc => doc.Id == documentId, ct)) return null;
        // Erst die Ziel-Tags sperren, dann die Zuordnung ändern. Ein gleichzeitiges Löschen der Tags muss bis zum Commit warten.
        var tags = new List<Tag>();
        foreach (var id in tagIds.Order())
        {
            var tag = await context.Tags.FromSqlInterpolated($"SELECT * FROM public.\"Tags\" WHERE \"Id\" = {id} FOR KEY SHARE").AsNoTracking().SingleOrDefaultAsync(ct);
            if (tag is null) throw new ApplicationValidationException("tagIds", $"Tag {id} does not exist.");
            tags.Add(tag);
        }
        await context.DocumentTags.Where(link => link.DocumentId == documentId).ExecuteDeleteAsync(ct);
        context.DocumentTags.AddRange(tagIds.Select(id => new DocumentTag { DocumentId = documentId, TagId = id }));
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        _logger.LogInformation("Tags für Dokument {DocumentId} ersetzt; {TagCount} Zuordnungen.", documentId, tagIds.Count);
        return tags.OrderBy(tag => tag.Name).ThenBy(tag => tag.Id).ToList();
    }
    private static async Task SaveAsync(PaperlessDbContext context, CancellationToken ct)
    {
        try { await context.SaveChangesAsync(ct); }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_Tags_NormalizedName" })
        {
            throw new ApplicationConflictException("A tag with this name already exists.", exception);
        }
    }
}
