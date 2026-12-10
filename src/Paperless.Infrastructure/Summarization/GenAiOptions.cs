namespace Paperless.Infrastructure.Summarization;

/// <summary>Lokale Einstellungen für den KI-Worker. Erst Enabled erlaubt das Versenden vorhandener und neuer OCR-Texte an den Anbieter.</summary>
public sealed class GenAiOptions
{
    /// <summary>Drei Minuten sind die obere Anbieterwartezeit; danach bleibt der Auftrag für einen begrenzten Wiederholungsversuch erhalten.</summary>
    internal const int MaxTimeoutSeconds = 180;
    /// <summary>256 Zeichen lassen Platz für einen API-Schlüssel und verhindern unbegrenzt große Authentifizierungsheader.</summary>
    internal const int MaxApiKeyCharacters = 256;

    public bool Enabled { get; set; }
    public string Endpoint { get; set; } = "https://generativelanguage.googleapis.com/";
    public bool AllowInsecureEndpoint { get; set; }
    public string Model { get; set; } = "gemini-3.8-flash";
    /// <summary>Nur im Worker lokal konfigurieren. Der Schlüssel darf weder in Logs noch in HTTP-URLs auftauchen.</summary>
    public string? ApiKey { get; set; }
    public string Language { get; set; } = "de";
    /// <summary>Eine Minute begrenzt die normale Anbieterwartezeit, ohne kurze Verzögerungen sofort abzubrechen.</summary>
    public int TimeoutSeconds { get; set; } = 60;
    /// <summary>100.000 Zeichen sind ein großzügiger Startwert für einzelne Dokumente und begrenzen Anbieteraufwand. Längere Texte werden abgelehnt statt gekürzt.</summary>
    public int MaxInputCharacters { get; set; } = 100_000;
}
