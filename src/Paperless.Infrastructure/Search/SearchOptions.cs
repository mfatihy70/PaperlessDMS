namespace Paperless.Infrastructure.Search;

/// <summary>Konfiguriert Suchdienst und Wiederanlauf. Laufzeitgrenzen müssen zur Bearbeitungsfreigabe passen.</summary>
public sealed class SearchOptions
{
    /// <summary>Im ungünstigen Fall erfolgen zwei Existenzprüfungen, Indexanlage und Schreiben: vier aufeinanderfolgende HTTP-Zugriffe.</summary>
    internal const int MaxRequestsPerWrite = 4;
    /// <summary>Zehn Sekunden Reserve lassen Zeit, das Schreibergebnis in PostgreSQL festzuhalten.</summary>
    internal const int WriteSaveBufferSeconds = 10;
    /// <summary>Eine Minute begrenzt einen einzelnen Suchzugriff und damit auch interaktive Wartezeiten.</summary>
    internal const int MaxTimeoutSeconds = 60;
    /// <summary>30 Sekunden verhindern eine sehr kurze Bearbeitungsfreigabe; die Startprüfung verlangt gegebenenfalls mehr.</summary>
    internal const int MinLeaseSeconds = 30;
    /// <summary>Zehn Minuten begrenzen eine verwaiste Indexbearbeitung nach einem Absturz.</summary>
    internal const int MaxLeaseSeconds = 600;
    /// <summary>Mindestens zwei Sekunden zwischen Indexprüfungen vermeiden ständige Datenbank- und Anbieterzugriffe.</summary>
    internal const int MinReconcileIntervalSeconds = 2;
    /// <summary>Spätestens alle fünf Minuten wird nach Verlust des Suchindex und fehlgeschlagener Synchronisierung gesehen.</summary>
    internal const int MaxReconcileIntervalSeconds = 300;

    public string Endpoint { get; set; } = "http://localhost:9200";
    public string IndexName { get; set; } = "paperless-documents-v1";
    public string? ApiKey { get; set; }
    /// <summary>Zehn Sekunden begrenzen einen einzelnen Zugriff auf den normalerweise lokalen Suchdienst.</summary>
    public int TimeoutSeconds { get; set; } = 10;
    /// <summary>Eine Minute deckt bis zu vier Zugriffe mit je zehn Sekunden sowie die Speicherreserve ab.</summary>
    public int LeaseSeconds { get; set; } = 60;
    /// <summary>30 Sekunden halten den Wiederaufbau zeitnah und begrenzen gleichzeitig regelmäßige Prüfzugriffe.</summary>
    public int ReconcileIntervalSeconds { get; set; } = 30;
}
