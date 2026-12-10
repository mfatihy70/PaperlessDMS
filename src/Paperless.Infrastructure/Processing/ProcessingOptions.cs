namespace Paperless.Infrastructure.Processing;

/// <summary>Konfiguration für Transport und Bearbeitung. Versand wird bis zur Broker-Bestätigung wiederholt; fachliche Verarbeitung hat eine eigene Versuchsgrenze.</summary>
public sealed class ProcessingOptions
{
    /// <summary>Eine Minute ist die obere Grenze eines einzelnen Brokerzugriffs; längere Blockaden verzögern alle anderen Outbox-Bereiche.</summary>
    internal const int MaxBrokerTimeoutSeconds = 60;
    /// <summary>Spätestens jede Minute wird nach Nachrichten gesehen, damit normale Arbeit nicht sehr lange liegen bleibt.</summary>
    internal const int MaxPollIntervalSeconds = 60;
    /// <summary>Eine Minute Mindestfreigabe vermeidet zu frühe Übernahmen; OCR/KI verlangen zusätzlich passende Laufzeitreserven.</summary>
    internal const int MinLeaseSeconds = 60;
    /// <summary>Zehn Minuten begrenzen die Wartezeit bis zur Übernahme nach einem abgestürzten Worker.</summary>
    internal const int MaxLeaseSeconds = 600;
    /// <summary>Höchstens zehn fachliche Versuche schützen vor endlos wiederholter OCR und KI-Kosten.</summary>
    internal const int MaxAllowedAttempts = 10;
    /// <summary>Höchstens fünf Minuten Grundabstand halten manuelle Retry-Konfigurationen im überschaubaren Bereich.</summary>
    internal const int MaxRetryDelaySeconds = 300;
    /// <summary>30 Sekunden Mindestabstand begrenzen unnötige erneute Zustellungen noch wartender Aufträge.</summary>
    internal const int MinRedeliverySeconds = 30;
    /// <summary>Eine Stunde begrenzt, wie lange eine als versendet markierte, aber unbearbeitete Nachricht auf Wiederanlauf warten muss.</summary>
    internal const int MaxRedeliverySeconds = 3600;

    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string UserName { get; set; } = "paperless_queue";
    public string Password { get; set; } = "paperless_queue_password";
    public string VirtualHost { get; set; } = "/";
    public bool UseSsl { get; set; }
    public bool DispatchEnabled { get; set; } = true;
    /// <summary>Zehn Sekunden lassen kurzen Netzwerkverzögerungen Raum und begrenzen einen blockierten Versand.</summary>
    public int BrokerTimeoutSeconds { get; set; } = 10;
    /// <summary>Zwei Sekunden halten lokale Hintergrundarbeit zeitnah, ohne die Datenbank ständig ohne Pause abzufragen.</summary>
    public int PollIntervalSeconds { get; set; } = 2;
    /// <summary>Fünf Minuten decken die normale OCR-Laufzeit samt Dateizugriff und Speicherung ab. Die tatsächliche Kombination wird beim Start geprüft.</summary>
    public int LeaseSeconds { get; set; } = 300;
    /// <summary>Drei Versuche überbrücken kurze Ausfälle und beenden wiederholt fehlschlagende Arbeit. Bewusster Projektstandard, keine externe Vorgabe.</summary>
    public int MaxAttempts { get; set; } = 3;
    /// <summary>Zehn Sekunden Grundabstand lassen kurze Ausfälle abklingen; mit der Versuchsnummer steigt der Abstand.</summary>
    public int RetryDelaySeconds { get; set; } = 10;
    /// <summary>Nach fünf Minuten darf ein noch unbearbeiteter Auftrag erneut zugestellt werden; doppelte Zustellungen werden anhand der IDs erkannt.</summary>
    public int RedeliverySeconds { get; set; } = 300;
}
