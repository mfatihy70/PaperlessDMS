using System.Diagnostics;
using Microsoft.AspNetCore.Routing;

namespace Paperless.REST.Logging;

/// <summary>Protokolliert jede HTTP-Anfrage mit Ergebnis, Dauer und Anfrage-ID. Inhalte, Suchbegriffe, Header und Zugangsdaten bleiben außerhalb des Logs.</summary>
public sealed class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
{
    /// <summary>Behält die Anfrage-ID auch für Service-Logs bei und protokolliert abgeschlossene, abgebrochene und unerwartet fehlgeschlagene Anfragen.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        using var scope = logger.BeginScope("Anfrage {RequestId}", context.TraceIdentifier);
        var started = Stopwatch.GetTimestamp();
        var unhandledFailure = false;
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            unhandledFailure = true;
            // Die Fehlerart genügt hier; fremde Exception-Texte können URLs, Zugangsdaten oder Inhalte enthalten.
            logger.LogError("Unbehandelter Fehler während Anfrage {RequestId}: {FailureType}.", context.TraceIdentifier, exception.GetType().Name);
            throw;
        }
        finally
        {
            // Die Routenvorlage enthält keine Suchparameter und gibt auch bei ungültigen URLs keine fremden Pfadtexte aus.
            var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "Route ohne Endpunkt";
            var status = unhandledFailure ? StatusCodes.Status500InternalServerError : context.Response.StatusCode;
            var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var cancelled = context.RequestAborted.IsCancellationRequested;
            var level = cancelled ? LogLevel.Information
                : status >= StatusCodes.Status500InternalServerError ? LogLevel.Error
                : status >= StatusCodes.Status400BadRequest && status != StatusCodes.Status404NotFound ? LogLevel.Warning
                : LogLevel.Information;
            logger.Log(level, "HTTP {Method} {Route}: Status {StatusCode}, Dauer {ElapsedMilliseconds:F1} ms, abgebrochen: {Cancelled}, Anfrage {RequestId}.",
                context.Request.Method, route, status, elapsed, cancelled, context.TraceIdentifier);
        }
    }
}
