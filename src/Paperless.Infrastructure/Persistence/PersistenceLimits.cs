namespace Paperless.Infrastructure.Persistence;

/// <summary>Benannte Längen des vorhandenen Schemas. Änderungen daran benötigen eine eigene Migration.</summary>
internal static class PersistenceLimits
{
    /// <summary>128 Zeichen lassen Platz für technische Objekt- und Modellreferenzen.</summary>
    internal const int ReferenceCharacters = 128;
    /// <summary>SHA-256 enthält 32 Bytes: Als Hexadezimaltext sind dies genau 64 Zeichen.</summary>
    internal const int Sha256HexCharacters = 64;
    /// <summary>32 Zeichen reichen für die bestehenden ausgeschriebenen Bearbeitungszustände.</summary>
    internal const int StateCharacters = 32;
    /// <summary>16 Zeichen reichen für die Indexaktionen Index und Remove.</summary>
    internal const int ActionCharacters = 16;
    /// <summary>64 Zeichen lassen verständliche, stabile Fehlercodes zu.</summary>
    internal const int ErrorCodeCharacters = 64;
    /// <summary>512 Zeichen begrenzen sichere Fehlerbeschreibungen; Inhalte und Anbieterantworten werden nicht gespeichert.</summary>
    internal const int ErrorDescriptionCharacters = 512;
    /// <summary>64 Zeichen bieten Platz für mehrere OCR-Sprachcodes, zum Beispiel deu+eng.</summary>
    internal const int OcrLanguageCharacters = 64;
    /// <summary>32 Zeichen reichen für einen einzelnen Sprachcode oder Anbieternamen.</summary>
    internal const int SummaryLabelCharacters = 32;
    /// <summary>255 Zeichen erhalten die bestehende Grenze für die technische Kennung des Suchindex.</summary>
    internal const int IndexIdentityCharacters = 255;
}
