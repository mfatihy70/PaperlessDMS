namespace Paperless.Infrastructure.Storage;

/// <summary>Lokale Dateispeicher-Einstellungen. Reservierungszeit und Bereinigungsintervall schützen noch laufende Uploads.</summary>
public sealed class MinioStorageOptions
{
    /// <summary>Die vorhandene MinIO-Prüfung verlangt mindestens drei Zeichen für die Zugangskennung.</summary>
    internal const int MinAccessKeyCharacters = 3;
    /// <summary>Die vorhandene MinIO-Prüfung verlangt mindestens acht Zeichen für das Geheimnis.</summary>
    internal const int MinSecretKeyCharacters = 8;
    /// <summary>Zwei Minuten begrenzen einzelne Speicherzugriffe und blockierte Uploads.</summary>
    internal const int MaxTimeoutSeconds = 120;
    /// <summary>Spätestens alle fünf Minuten werden fällige alte Dateien geprüft.</summary>
    internal const int MaxCleanupIntervalSeconds = 300;
    /// <summary>Mindestens fünf Minuten geben Upload und Prüfung Zeit vor der Bereinigung eines noch unbestätigten Originals.</summary>
    internal const int MinUploadLeaseMinutes = 5;
    /// <summary>Zwei Stunden begrenzen, wie lange ein abgebrochener Upload ohne aktive Dokumentreferenz liegen bleibt.</summary>
    internal const int MaxUploadLeaseMinutes = 120;

    public string Endpoint { get; set; } = string.Empty;
    public string AccessKey { get; set; } = string.Empty;
    public string SecretKey { get; set; } = string.Empty;
    public string BucketName { get; set; } = "paperless-documents";
    public bool UseSsl { get; set; }
    /// <summary>30 Sekunden lassen einem lokalen Dateizugriff ausreichend Zeit und begrenzen blockierte Downloads.</summary>
    public int TimeoutSeconds { get; set; } = 30;
    public bool CleanupEnabled { get; set; } = true;
    /// <summary>30 Sekunden halten die Bereinigung zeitnah, ohne die Datenbank laufend abzufragen.</summary>
    public int CleanupIntervalSeconds { get; set; } = 30;
    /// <summary>Zehn Minuten lassen Zeit für Upload, Rücklesen und Metadaten-Commit; danach darf eine unbenutzte Datei bereinigt werden.</summary>
    public int UploadLeaseMinutes { get; set; } = 10;
}
