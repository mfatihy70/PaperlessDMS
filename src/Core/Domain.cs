using Microsoft.EntityFrameworkCore;
namespace Core;

public class Document
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Title { get; set; }
    public required string FileName { get; set; }
    public long Size { get; set; }
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
}

/// <summary>Additional use case: documents are filed into categories.</summary>
public class Category
{
    public int Id { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
}

public class Db(DbContextOptions<Db> options) : DbContext(options)
{
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Category> Categories => Set<Category>();
    protected override void OnModelCreating(ModelBuilder b)
    {
        // Deleting a category keeps its documents, they just become unassigned
        b.Entity<Document>().HasOne(d => d.Category).WithMany().HasForeignKey(d => d.CategoryId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Category>().HasIndex(c => c.Name).IsUnique();
    }
}

/// <summary>Repository pattern: the only place that queries the database.</summary>
public class DocumentRepository(Db db)
{
    public Task<List<Document>> All() => db.Documents.Include(d => d.Category).OrderByDescending(d => d.UploadedAt).ToListAsync();
    public Task<Document?> Find(Guid id) => db.Documents.Include(d => d.Category).FirstOrDefaultAsync(d => d.Id == id);
    public void Add(Document d) => db.Documents.Add(d);
    public void Remove(Document d) => db.Documents.Remove(d);
    public Task<List<Category>> Categories() => db.Categories.OrderBy(c => c.Name).ToListAsync();
    public void Add(Category c) => db.Categories.Add(c);
    public void Remove(Category c) => db.Categories.Remove(c);
    public Task Save() => db.SaveChangesAsync();
}

// Layer-specific exceptions
public class ValidationException(string m) : Exception(m);
public class StorageException(string m, Exception e) : Exception(m, e);
public class QueueException(string m, Exception e) : Exception(m, e);
public class SearchException(string m) : Exception(m);
public class OcrException(string m) : Exception(m);

// Interfaces to the outside world, so tests can replace them with fakes
public interface IStorage { Task Put(Guid id, byte[] data); Task<byte[]> Get(Guid id); Task Delete(Guid id); }
public interface IQueue { Task Publish<T>(string queue, T message); }
public interface ISearch { Task Index(IndexJob job); Task<List<Guid>> Find(string term); Task Delete(Guid id); Task<string?> Text(Guid id); }
public interface IOcr { Task<string> Read(byte[] pdf); }

// Queue messages
public record OcrJob(Guid Id, string FileName);
public record IndexJob(Guid Id, string FileName, string Content);
public static class Queues { public const string Ocr = "ocr", Index = "index"; }
