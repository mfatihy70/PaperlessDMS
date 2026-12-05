using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Paperless.Application.Abstractions;
using Paperless.Infrastructure.Search;

namespace Paperless.REST.Tests;

public sealed class ElasticsearchIndexTests
{
    [Fact]
    public async Task SearchAsync_includes_a_prefix_clause_for_partial_final_terms()
    {
        var handler = new SearchHandler();
        using var client = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:9200/") };
        var index = new ElasticsearchIndex(client, Options.Create(new SearchOptions()));

        await index.SearchAsync(new SearchQuery("ai", false, 1, 10), CancellationToken.None);

        using var request = JsonDocument.Parse(handler.SearchRequestBody!);
        var clauses = request.RootElement.GetProperty("query").GetProperty("bool")
            .GetProperty("must")[0].GetProperty("bool").GetProperty("should");
        var prefixClause = clauses.EnumerateArray()
            .Select(clause => clause.GetProperty("multi_match"))
            .Single(clause => clause.GetProperty("type").GetString() == "bool_prefix");

        Assert.Equal("ai", prefixClause.GetProperty("query").GetString());
        Assert.Equal("text", prefixClause.GetProperty("fields")[2].GetString());
        Assert.Contains(
            clauses.EnumerateArray().Select(clause => clause.GetProperty("multi_match")),
            clause => clause.GetProperty("type").GetString() == "best_fields");
    }

    private sealed class SearchHandler : HttpMessageHandler
    {
        public string? SearchRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Method == HttpMethod.Head)
                return new HttpResponseMessage(HttpStatusCode.OK);

            if (request.Method == HttpMethod.Post && request.Content is not null)
            {
                SearchRequestBody = await request.Content.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        """{"timed_out":false,"_shards":{"failed":0},"hits":{"total":{"value":0,"relation":"eq"},"hits":[]}}""",
                        Encoding.UTF8,
                        "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }
}
