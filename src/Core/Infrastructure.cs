using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Minio;
using Minio.DataModel.Args;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
namespace Core;

public class MinioStorage(IMinioClient minio) : IStorage
{
    private const string Bucket = "documents";

    public Task Put(Guid id, byte[] data) => Run(async () =>
    {
        if (!await minio.BucketExistsAsync(new BucketExistsArgs().WithBucket(Bucket)))
            await minio.MakeBucketAsync(new MakeBucketArgs().WithBucket(Bucket));
        await minio.PutObjectAsync(new PutObjectArgs().WithBucket(Bucket).WithObject($"{id}.pdf")
            .WithStreamData(new MemoryStream(data)).WithObjectSize(data.Length).WithContentType("application/pdf"));
    });

    public async Task<byte[]> Get(Guid id)
    {
        var buffer = new MemoryStream();
        await Run(() => minio.GetObjectAsync(new GetObjectArgs().WithBucket(Bucket).WithObject($"{id}.pdf")
            .WithCallbackStream((s, ct) => s.CopyToAsync(buffer, ct))));
        return buffer.ToArray();
    }

    public Task Delete(Guid id) => Run(() => minio.RemoveObjectAsync(new RemoveObjectArgs().WithBucket(Bucket).WithObject($"{id}.pdf")));

    private static async Task Run(Func<Task> action)
    {
        try { await action(); }
        catch (Exception e) { throw new StorageException("File storage failed.", e); }
    }
}

public class RabbitQueue(IConfiguration config) : IQueue, IAsyncDisposable
{
    private readonly SemaphoreSlim _lock = new(1); // a channel must not be used concurrently
    private IConnection? _connection;
    private IChannel? _channel;

    private async Task<IChannel> Channel()
    {
        if (_channel is { IsOpen: true }) return _channel;
        _connection ??= await new ConnectionFactory { HostName = config["Rabbit:Host"] ?? "rabbitmq",
            UserName = config["Rabbit:User"] ?? "guest", Password = config["Rabbit:Password"] ?? "guest" }.CreateConnectionAsync();
        // Publisher confirms: publishing only returns once the broker has the message
        return _channel = await _connection.CreateChannelAsync(new CreateChannelOptions(true, true));
    }

    // Failed messages are moved to "<name>.failed" instead of looping forever
    private static async Task Declare(IChannel c, string name)
    {
        await c.QueueDeclareAsync(name + ".failed", true, false, false);
        await c.QueueDeclareAsync(name, true, false, false, new Dictionary<string, object?>
        { ["x-dead-letter-exchange"] = "", ["x-dead-letter-routing-key"] = name + ".failed" });
    }

    public async Task Publish<T>(string queue, T message)
    {
        await _lock.WaitAsync();
        try
        {
            var channel = await Channel();
            await Declare(channel, queue);
            await channel.BasicPublishAsync("", queue, true, new BasicProperties { Persistent = true },
                JsonSerializer.SerializeToUtf8Bytes(message));
        }
        catch (Exception e) { throw new QueueException("Could not send message.", e); }
        finally { _lock.Release(); }
    }

    public async Task Consume<T>(string queue, Func<T, Task> handle, ILogger log, CancellationToken stop)
    {
        var channel = await Channel();
        await Declare(channel, queue);
        await channel.BasicQosAsync(0, 1, false); // one job at a time; scale by adding containers
        var consumer = new AsyncEventingBasicConsumer(channel);
        consumer.ReceivedAsync += async (_, msg) =>
        {
            try
            {
                var job = JsonSerializer.Deserialize<T>(msg.Body.Span)!;
                log.LogInformation("Received {Job} on {Queue}", typeof(T).Name, queue);
                await handle(job);
                await channel.BasicAckAsync(msg.DeliveryTag, false);
                log.LogInformation("Finished message on {Queue}", queue);
            }
            catch (Exception e)
            {
                log.LogError(e, "Message on {Queue} failed", queue);
                await channel.BasicNackAsync(msg.DeliveryTag, false, false);
            }
        };
        await channel.BasicConsumeAsync(queue, false, consumer, stop);
        await Task.Delay(Timeout.Infinite, stop);
    }

    public async ValueTask DisposeAsync()
    {
        if (_channel is not null) await _channel.DisposeAsync();
        if (_connection is not null) await _connection.DisposeAsync();
    }
}

/// <summary>Elasticsearch through its plain REST API, no client library needed.</summary>
public class ElasticSearch(HttpClient http) : ISearch
{
    public async Task Index(IndexJob job) =>
        Check(await http.PutAsJsonAsync($"documents/_doc/{job.Id}?refresh=true", new { job.FileName, job.Content }));

    public async Task<List<Guid>> Find(string term)
    {
        string[] fields = ["content", "fileName"];
        var response = await http.PostAsJsonAsync("documents/_search", new
        {
            size = 100, _source = false,
            query = new { @bool = new { should = new object[] {
                new { multi_match = new { query = term, fields, fuzziness = "AUTO" } },  // typos
                new { multi_match = new { query = term, fields, type = "phrase_prefix" } } // word beginnings
            } } }
        });
        if (response.StatusCode == HttpStatusCode.NotFound) return []; // nothing indexed yet
        Check(response);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        return json.GetProperty("hits").GetProperty("hits").EnumerateArray()
            .Select(h => Guid.Parse(h.GetProperty("_id").GetString()!)).ToList();
    }

    /// <summary>The OCR text of one document, or null while it is still being processed.</summary>
    public async Task<string?> Text(Guid id)
    {
        var response = await http.GetAsync($"documents/_source/{id}");
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        Check(response);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("content").GetString();
    }

    public async Task Delete(Guid id)
    {
        var response = await http.DeleteAsync($"documents/_doc/{id}?refresh=true");
        if (response.StatusCode != HttpStatusCode.NotFound) Check(response);
    }

    private static void Check(HttpResponseMessage r)
    {
        if (!r.IsSuccessStatusCode) throw new SearchException($"Elasticsearch returned {r.StatusCode}.");
    }
}

/// <summary>Registrations shared by the API and both workers.</summary>
public static class Setup
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection s, IConfiguration c)
    {
        s.AddSingleton<IMinioClient>(_ => new MinioClient().WithEndpoint(c["Minio:Endpoint"] ?? "minio:9000")
            .WithCredentials(c["Minio:User"], c["Minio:Password"]).WithSSL(false).Build());
        s.AddSingleton<IStorage, MinioStorage>();
        s.AddSingleton<RabbitQueue>();
        s.AddSingleton<IQueue>(p => p.GetRequiredService<RabbitQueue>());
        s.AddSingleton<ISearch>(_ => new ElasticSearch(new HttpClient { BaseAddress = new Uri(c["Elastic:Url"] ?? "http://elasticsearch:9200") }));
        return s;
    }
}

/// <summary>Generic background worker: one queue, one handler.</summary>
public class QueueWorker<T>(RabbitQueue rabbit, string queue, Func<T, Task> handle, ILogger<QueueWorker<T>> log) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stop) => rabbit.Consume(queue, handle, log, stop);
}
