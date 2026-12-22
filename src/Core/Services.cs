namespace Core;

/// <summary>Business logic behind the REST endpoints.</summary>
public class DocumentService(DocumentRepository repo, IStorage storage, IQueue queue, ISearch search)
{
    public const int MaxBytes = 20 * 1024 * 1024;

    public async Task<Document> Upload(string? title, string fileName, byte[] data, int? categoryId = null)
    {
        await CheckCategory(categoryId);
        if (data.Length is 0 or > MaxBytes) throw new ValidationException("File must be between 1 byte and 20 MB.");
        if (!data.AsSpan().StartsWith("%PDF"u8)) throw new ValidationException("Only PDF files are allowed.");
        var doc = new Document { Title = Clean(string.IsNullOrWhiteSpace(title) ? fileName : title), FileName = fileName, Size = data.Length, CategoryId = categoryId };
        // File first, then metadata, then the message: a worker never sees a job without its file
        await storage.Put(doc.Id, data);
        repo.Add(doc);
        await repo.Save();
        await queue.Publish(Queues.Ocr, new OcrJob(doc.Id, fileName));
        return doc;
    }

    public async Task<Document?> Update(Guid id, string title, int? categoryId)
    {
        var doc = await repo.Find(id);
        if (doc is null) return null;
        await CheckCategory(categoryId);
        (doc.Title, doc.CategoryId) = (Clean(title), categoryId);
        await repo.Save();
        return await repo.Find(id);
    }

    /// <summary>Creates a category (id = null) or changes an existing one.</summary>
    public async Task<Category?> SaveCategory(int? id, string name, string? description)
    {
        name = name.Trim();
        if (name.Length is 0 or > 100) throw new ValidationException("Name needs 1 to 100 characters.");
        var all = await repo.Categories();
        if (all.Any(c => c.Id != id && c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ValidationException("This category already exists.");
        var category = id is null ? new Category { Name = name } : all.Find(c => c.Id == id);
        if (category is null) return null;
        (category.Name, category.Description) = (name, description?.Trim());
        if (id is null) repo.Add(category);
        await repo.Save();
        return category;
    }

    public async Task<bool> DeleteCategory(int id)
    {
        var category = (await repo.Categories()).Find(c => c.Id == id);
        if (category is null) return false;
        repo.Remove(category);
        await repo.Save();
        return true;
    }

    private async Task CheckCategory(int? id)
    {
        if (id is not null && (await repo.Categories()).All(c => c.Id != id))
            throw new ValidationException("Unknown category.");
    }

    public async Task<bool> Delete(Guid id)
    {
        var doc = await repo.Find(id);
        if (doc is null) return false;
        repo.Remove(doc);
        await repo.Save();
        await storage.Delete(id);
        await search.Delete(id);
        return true;
    }

    /// <summary>Full-text hits from Elasticsearch, plus title and tag matches from the database.</summary>
    public async Task<List<Document>> Search(string term)
    {
        var hits = (await search.Find(term)).ToHashSet();
        return (await repo.All()).Where(d => hits.Contains(d.Id)
            || d.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
            || d.Category?.Name.Equals(term, StringComparison.OrdinalIgnoreCase) == true).ToList();
    }

    private static string Clean(string title) =>
        title.Trim() is { Length: > 0 and <= 200 } t ? t : throw new ValidationException("Title needs 1 to 200 characters.");
}

/// <summary>Worker 1: fetch PDF, run OCR, hand the text to the indexing queue.</summary>
public class OcrHandler(IStorage storage, IOcr ocr, IQueue queue)
{
    public async Task Handle(OcrJob job)
    {
        var text = await ocr.Read(await storage.Get(job.Id));
        await queue.Publish(Queues.Index, new IndexJob(job.Id, job.FileName, text));
    }
}
