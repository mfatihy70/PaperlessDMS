using Core;
using Microsoft.EntityFrameworkCore;
using Xunit;

// One fake for all external services; the database is EF's in-memory provider
class Fake : IStorage, IQueue, ISearch, IOcr
{
    public Dictionary<Guid, byte[]> Files = [];
    public List<object> Sent = [];
    public List<Guid> Hits = [];
    public Task Put(Guid id, byte[] d) { Files[id] = d; return Task.CompletedTask; }
    public Task<byte[]> Get(Guid id) => Task.FromResult(Files[id]);
    public Task Delete(Guid id) { Files.Remove(id); return Task.CompletedTask; }
    public Task Publish<T>(string q, T m) { Sent.Add(m!); return Task.CompletedTask; }
    public Task Index(IndexJob j) => Task.CompletedTask;
    public Task<List<Guid>> Find(string t) => Task.FromResult(Hits);
    public Task<string?> Text(Guid id) => Task.FromResult<string?>(null);
    public Task<string> Read(byte[] pdf) => Task.FromResult("Hello World");
}

public class DocumentTests
{
    private readonly Fake fake = new();
    private readonly DocumentRepository repo = new(new Db(new DbContextOptionsBuilder<Db>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options));
    private DocumentService Service => new(repo, fake, fake, fake);
    private Task<Document> Upload() => Service.Upload(null, "a.pdf", "%PDF-1.7"u8.ToArray());

    [Fact] public async Task Upload_persists_stores_and_queues()
    {
        var doc = await Upload();
        Assert.NotNull(await repo.Find(doc.Id));
        Assert.True(fake.Files.ContainsKey(doc.Id));
        Assert.Equal(new OcrJob(doc.Id, "a.pdf"), Assert.Single(fake.Sent));
    }

    [Fact] public async Task Upload_rejects_non_pdf()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Service.Upload("x", "x.pdf", [1, 2, 3, 4]));
        Assert.Empty(fake.Files);
    }

    [Fact] public async Task Update_assigns_category()
    {
        var category = await Service.SaveCategory(null, " Invoices ", null);
        var doc = await Upload();
        var updated = await Service.Update(doc.Id, "New", category!.Id);
        Assert.Equal("Invoices", updated!.Category!.Name);
        await Assert.ThrowsAsync<ValidationException>(() => Service.SaveCategory(null, "invoices", null));
    }

    [Fact] public async Task Search_returns_index_hits()
    {
        var doc = await Upload();
        fake.Hits.Add(doc.Id);
        Assert.Equal(doc.Id, Assert.Single(await Service.Search("hello")).Id);
    }

    [Fact] public async Task Delete_removes_everything()
    {
        var doc = await Upload();
        Assert.True(await Service.Delete(doc.Id));
        Assert.Null(await repo.Find(doc.Id));
        Assert.Empty(fake.Files);
    }

    [Fact] public async Task Ocr_sends_text_to_indexer()
    {
        var id = Guid.NewGuid();
        fake.Files[id] = [];
        await new OcrHandler(fake, fake, fake).Handle(new OcrJob(id, "a.pdf"));
        Assert.Equal(new IndexJob(id, "a.pdf", "Hello World"), Assert.Single(fake.Sent));
    }
}
