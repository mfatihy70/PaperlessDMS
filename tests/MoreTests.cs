using System.Net;
using Core;
using Microsoft.EntityFrameworkCore;
using Xunit;

// Upload validation, failures, management and search
public class UseCaseTests
{
    private readonly Fake fake = new();
    private readonly DocumentRepository repo = new(new Db(new DbContextOptionsBuilder<Db>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options));
    private DocumentService Service => new(repo, fake, fake, fake);
    private static byte[] Pdf => "%PDF-1.7"u8.ToArray();

    [Theory, InlineData(0), InlineData(DocumentService.MaxBytes + 1)]
    public async Task Upload_rejects_bad_size(int size) =>
        await Assert.ThrowsAsync<ValidationException>(() => Service.Upload("x", "x.pdf", new byte[size]));

    [Fact] public async Task Upload_rejects_long_title_and_unknown_category()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Service.Upload(new string('a', 201), "x.pdf", Pdf));
        await Assert.ThrowsAsync<ValidationException>(() => Service.Upload("x", "x.pdf", Pdf, 99));
        Assert.Empty(fake.Files);
        Assert.Empty(fake.Sent);
    }

    [Fact] public async Task Upload_stops_when_storage_fails()
    {
        var service = new DocumentService(repo, new BrokenStorage(), fake, fake);
        await Assert.ThrowsAsync<StorageException>(() => service.Upload("x", "x.pdf", Pdf));
        Assert.Empty(await repo.All());
        Assert.Empty(fake.Sent);
    }

    [Fact] public async Task Missing_items_are_reported()
    {
        Assert.Null(await Service.Update(Guid.NewGuid(), "x", null));
        Assert.False(await Service.Delete(Guid.NewGuid()));
        Assert.False(await Service.DeleteCategory(99));
        Assert.Null(await Service.SaveCategory(99, "x", null));
    }

    [Fact] public async Task Category_can_be_renamed_and_deleted()
    {
        var category = (await Service.SaveCategory(null, "Bills", "monthly"))!;
        var doc = await Service.Upload("x", "x.pdf", Pdf, category.Id);
        await Service.SaveCategory(category.Id, "Invoices", null);
        Assert.Equal("Invoices", Assert.Single(await repo.Categories()).Name);
        Assert.True(await Service.DeleteCategory(category.Id));
        Assert.Null((await repo.Find(doc.Id))!.CategoryId); // the document survives
    }

    [Fact] public async Task Search_matches_title_and_category()
    {
        var category = (await Service.SaveCategory(null, "Invoices", null))!;
        var doc = await Service.Upload("Electricity March", "x.pdf", Pdf, category.Id);
        Assert.Equal(doc.Id, Assert.Single(await Service.Search("electric")).Id);
        Assert.Equal(doc.Id, Assert.Single(await Service.Search("invoices")).Id);
        Assert.Empty(await Service.Search("zebra"));
    }

    private class BrokenStorage : IStorage
    {
        public Task Put(Guid id, byte[] d) => throw new StorageException("down", new IOException());
        public Task<byte[]> Get(Guid id) => throw new NotSupportedException();
        public Task Delete(Guid id) => throw new NotSupportedException();
    }
}

// The Elasticsearch adapter (used by indexer, search and preview) against a fake HTTP server
public class ElasticSearchTests
{
    private class Server(HttpStatusCode status, string json) : HttpMessageHandler
    {
        public string Request = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c)
        {
            Request = $"{r.Method} {r.RequestUri!.PathAndQuery} {(r.Content is null ? "" : await r.Content.ReadAsStringAsync(c))}";
            return new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        }
    }
    private static ElasticSearch Client(Server s) => new(new HttpClient(s) { BaseAddress = new Uri("http://es") });

    [Fact] public async Task Index_stores_the_text()
    {
        var server = new Server(HttpStatusCode.OK, "{}");
        var id = Guid.NewGuid();
        await Client(server).Index(new IndexJob(id, "a.pdf", "Hello World"));
        Assert.StartsWith($"PUT /documents/_doc/{id}", server.Request);
        Assert.Contains("Hello World", server.Request);
    }

    [Fact] public async Task Find_asks_for_fuzzy_matches_and_reads_ids()
    {
        var id = Guid.NewGuid();
        var server = new Server(HttpStatusCode.OK, $$"""{"hits":{"hits":[{"_id":"{{id}}"}]}}""");
        Assert.Equal(id, Assert.Single(await Client(server).Find("helo")));
        Assert.Contains("\"fuzziness\":\"AUTO\"", server.Request);
    }

    [Fact] public async Task Missing_index_or_text_is_not_an_error()
    {
        var client = Client(new Server(HttpStatusCode.NotFound, "{}"));
        Assert.Empty(await client.Find("x"));
        Assert.Null(await client.Text(Guid.NewGuid()));
        await client.Delete(Guid.NewGuid());
    }

    [Fact] public async Task Server_errors_become_SearchException() =>
        await Assert.ThrowsAsync<SearchException>(() => Client(new Server(HttpStatusCode.InternalServerError, "{}")).Find("x"));
}
