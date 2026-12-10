namespace Paperless.Application.Configuration;

/// <summary>Gemeinsame Grenzen: API, Prüfung und Datenbank verwenden dieselben Werte.</summary>
public static class ContentLimits
{
    /// <summary>25 MiB lassen übliche Scans zu und begrenzen den Speicherbedarf der vollständigen Dateiprüfung.</summary>
    public const long MaxOriginalBytes = 25 * 1024 * 1024;
    /// <summary>27 MiB geben dem Original zwei MiB Platz für die übrigen Upload-Felder und deren Verpackung.</summary>
    public const long MaxUploadRequestBytes = 27 * 1024 * 1024;
    /// <summary>255 Zeichen erhalten die bestehende Datenbankgrenze für Titel und Dateinamen und begrenzen Metadaten.</summary>
    public const int MaxDocumentNameCharacters = 255;
    /// <summary>100 Zeichen reichen als kurze Kategoriebezeichnung und entsprechen dem bestehenden Schema.</summary>
    public const int MaxCategoryNameCharacters = 100;
    /// <summary>100 Zeichen halten Tags als kurze Bezeichnungen lesbar; auch der normalisierte Name muss hineinpassen.</summary>
    public const int MaxTagNameCharacters = 100;
    /// <summary>1.000 Zeichen bieten Raum für eine kurze Erläuterung, ohne Tags zu zusätzlichen Dokumenten zu machen.</summary>
    public const int MaxTagDescriptionCharacters = 1000;
    /// <summary>50 Tags sind ein großzügiger Startwert und begrenzen den Aufwand einer einzelnen Dokumentzuordnung.</summary>
    public const int MaxTagsPerDocument = 50;
    /// <summary>Eine Million Zeichen erlauben längere Dokumente und begrenzen Speicher und gespeicherten OCR-Text.</summary>
    public const int MaxOcrTextCharacters = 1_000_000;
    /// <summary>4.000 Zeichen halten Zusammenfassungen kurz; Prompt, Prüfung und Speicherung müssen übereinstimmen.</summary>
    public const int MaxSummaryCharacters = 4000;
    /// <summary>200 Zeichen reichen für eine Suchphrase und begrenzen versehentlich sehr große Anfragen.</summary>
    public const int MaxSearchQueryCharacters = 200;
    /// <summary>100 Treffer pro Seite begrenzen Antwortgröße und anschließende Prüfung gegen PostgreSQL.</summary>
    public const int MaxSearchPageSize = 100;
    /// <summary>10.000 Treffer entsprechen dem verwendeten Elasticsearch-Seitenfenster; darüber muss die Suche eingegrenzt werden.</summary>
    public const int MaxSearchResultWindow = 10_000;
    /// <summary>80 KiB ist die übliche .NET-Kopierpuffergröße: Lesen in kleinen Blöcken vermeidet eine weitere große Zwischenkopie.</summary>
    public const int StreamBufferBytes = 81_920;
}
