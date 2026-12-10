using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Logging;
using Paperless.REST.Logging;

namespace Paperless.REST.Tests;

public class RequestLoggingMiddlewareTests
{
    [Theory]
    [InlineData(200, LogLevel.Information)]
    [InlineData(404, LogLevel.Information)]
    [InlineData(400, LogLevel.Warning)]
    [InlineData(503, LogLevel.Error)]
    public async Task CompletedRequest_LogsStatusLevelAndCorrelationWithoutSensitiveInput(int status, LogLevel expectedLevel)
    {
        var context = CreateContext();
        var logger = new RecordingLogger();
        var middleware = new RequestLoggingMiddleware(http =>
        {
            http.Response.StatusCode = status;
            return Task.CompletedTask;
        }, logger);

        await middleware.InvokeAsync(context);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(expectedLevel, entry.Level);
        Assert.Contains("request-check", entry.Message);
        Assert.Contains(status.ToString(), entry.Message);
        Assert.Contains("/api/Documents/{id}", entry.Message);
        Assert.DoesNotContain("private-value", entry.Message);
        Assert.Contains("request-check", logger.RequestIds);
        Assert.Contains(logger.ScopeTexts, text => text.Contains("request-check"));
    }

    [Fact]
    public async Task UnexpectedFailure_IsRethrownAndLoggedWithoutExceptionContents()
    {
        var context = CreateContext();
        var logger = new RecordingLogger();
        var error = new InvalidOperationException("private-value-from-provider");
        var middleware = new RequestLoggingMiddleware(_ => throw error, logger);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.InvokeAsync(context));

        Assert.Same(error, actual);
        Assert.All(logger.Entries, entry =>
        {
            Assert.Equal(LogLevel.Error, entry.Level);
            Assert.DoesNotContain("private-value", entry.Message);
        });
        Assert.Contains(logger.Entries, entry => entry.Message.Contains("500"));
    }

    [Fact]
    public async Task ClientCancellation_IsRethrownWithoutReportingAnApplicationError()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var context = CreateContext();
        context.RequestAborted = cancellation.Token;
        var logger = new RecordingLogger();
        var middleware = new RequestLoggingMiddleware(_ => throw new OperationCanceledException(cancellation.Token), logger);

        await Assert.ThrowsAsync<OperationCanceledException>(() => middleware.InvokeAsync(context));

        Assert.Equal(LogLevel.Information, Assert.Single(logger.Entries).Level);
    }

    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext { TraceIdentifier = "request-check" };
        context.Request.Method = "GET";
        context.Request.Path = "/api/Documents/private-value-from-path";
        context.Request.QueryString = new QueryString("?q=private-value-from-query");
        context.Request.Headers.Authorization = "Bearer private-value-from-header";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("private-value-from-body"));
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse("/api/Documents/{id}"),
            0, EndpointMetadataCollection.Empty, "Documents"));
        return context;
    }

    private sealed class RecordingLogger : ILogger<RequestLoggingMiddleware>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];
        public List<string> RequestIds { get; } = [];
        public List<string> ScopeTexts { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            ScopeTexts.Add(state.ToString()!);
            if (state is IEnumerable<KeyValuePair<string, object>> values)
                foreach (var pair in values)
                    if (pair.Key == "RequestId") RequestIds.Add(pair.Value.ToString()!);
            return null;
        }
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
