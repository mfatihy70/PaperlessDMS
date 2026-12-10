namespace Paperless.Infrastructure.Processing;

/// <summary>Benannte Betriebsgrenzen der Nachrichtenverarbeitung; die bisherigen Werte bleiben erhalten.</summary>
internal static class MessagingLimits
{
    /// <summary>Version 1 bezeichnet das bestehende Nachrichtenformat. Änderungen daran benötigen auch eine bewusste Anpassung der Empfänger.</summary>
    internal const int MessageSchemaVersion = 1;
    /// <summary>25 Nachrichten bilden ein kleines Paket: Danach kommen andere Outbox-Speicher an die Reihe. Praktischer Startwert ohne Messanspruch.</summary>
    internal const int MaxMessagesPerStoreAndCycle = 25;
    /// <summary>8 KiB reichen für IDs und sichere Fehlerangaben. Datei- und OCR-Inhalte gehören nicht in die Nachricht.</summary>
    internal const int MaxMessageBytes = 8192;
    /// <summary>10.000 wartende Nachrichten begrenzen den Broker-Speicher; weitere Sendungen bleiben nach Ablehnung in der Outbox.</summary>
    internal const int MaxQueuedMessages = 10_000;
    /// <summary>20 Zustellungen fangen wiederholte Verbindungsabbrüche ab; fachliche Versuche werden separat strenger begrenzt.</summary>
    internal const int MaxBrokerDeliveries = 20;
    /// <summary>15 Sekunden lassen nach dem Broker-Zeitlimit noch Zeit, das Versandresultat in PostgreSQL festzuhalten.</summary>
    internal const int PublishLeaseBufferSeconds = 15;
    /// <summary>Höchstens eine Minute Versandpause verhindert eine schnelle Dauerschleife bei längerem Ausfall.</summary>
    internal const int MaxPublishRetrySeconds = 60;
    /// <summary>Nach 30 Fehlversuchen wächst der Versandabstand nicht weiter; der Auftrag bleibt erhalten.</summary>
    internal const int MaxRetryBackoffFactor = 30;
    /// <summary>Sieben Tage halten bestätigte Fehlernachrichten für die Fehlersuche vor, ohne die Outbox unbegrenzt wachsen zu lassen.</summary>
    internal const int PublishedFailureRetentionDays = 7;
    /// <summary>Fünf Sekunden zwischen Verbindungsversuchen verhindern eine schnelle Fehlerschleife bei ausgefallenem RabbitMQ.</summary>
    internal const int ReconnectDelaySeconds = 5;
    /// <summary>Zwei Sekunden vermeiden ständige Datenbankabfragen, solange ein anderer Worker den Auftrag bearbeitet.</summary>
    internal const int BusyRetryDelaySeconds = 2;
    /// <summary>30 Sekunden Herzschlag erkennen Verbindungsabbrüche, ohne auf kurze Verzögerungen sofort zu reagieren.</summary>
    internal const int HeartbeatSeconds = 30;
    /// <summary>Ein Drittel des Gesamtlimits ist für einen Verbindungsversuch reserviert; der Rest für Adress-Fallback und Kanaleinrichtung.</summary>
    internal const double ConnectionTimeoutDivisor = 3d;
    /// <summary>Ein Auftrag pro Worker hält Speicherverbrauch und gleichzeitige OCR-/KI-Arbeit überschaubar.</summary>
    internal const ushort ConsumerPrefetchCount = 1;
    /// <summary>30 Sekunden Reserve für das Speichern nach Datei-, OCR- oder KI-Zugriff; beim Start wird diese Reserve geprüft.</summary>
    internal const int ResultSaveBufferSeconds = 30;
}
