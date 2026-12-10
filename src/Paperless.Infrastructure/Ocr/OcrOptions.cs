using Paperless.Application.Configuration;

namespace Paperless.Infrastructure.Ocr;

/// <summary>Einstellbare OCR-Grenzen schützen Speicher und Laufzeit bei fremden Dokumenten. Die bestehenden Standardwerte bleiben erhalten.</summary>
public sealed class OcrOptions
{
    /// <summary>Fünf Minuten sind die obere OCR-Laufzeit; die Worker-Freigabe muss länger gelten.</summary>
    internal const int MaxTimeoutSeconds = 300;
    /// <summary>100 Seiten begrenzen den maximal konfigurierbaren Aufwand eines einzelnen Dokuments.</summary>
    internal const int MaxAllowedPages = 100;
    /// <summary>Unter 1.000 Pixeln längster Bildseite würden übliche Scans für die Erkennung stark verkleinert.</summary>
    internal const int MinRenderDimension = 1000;
    /// <summary>6.000 Pixel begrenzen die Auflösung und damit große temporäre Bilder bei PDF-Seiten.</summary>
    internal const int MaxRenderDimension = 6000;
    /// <summary>Eine Million Pixel als Mindestbudget passt zur kleinsten erlaubten PDF-Auflösung.</summary>
    internal const int MinImagePixels = 1_000_000;
    /// <summary>50 Millionen Pixel begrenzen auch bei manueller Konfiguration den Speicherbedarf einzelner Bilder.</summary>
    internal const int MaxAllowedImagePixels = 50_000_000;

    public string Languages { get; set; } = "deu+eng";
    public string TesseractPath { get; set; } = "tesseract";
    public string PdfInfoPath { get; set; } = "pdfinfo";
    public string PdfToPpmPath { get; set; } = "pdftoppm";
    public string PdfToTextPath { get; set; } = "pdftotext";
    /// <summary>Zwei Minuten lassen mehrere Seiten erkennen und begrenzen blockierte Werkzeuge.</summary>
    public int TimeoutSeconds { get; set; } = 120;
    /// <summary>25 Seiten sind ein praktischer Standard für übliche Dokumente und begrenzen lange Aufträge; die Grenze ist konfigurierbar.</summary>
    public int MaxPages { get; set; } = 25;
    /// <summary>Die Standardgrenze entspricht dem maximal gespeicherten OCR-Text und verhindert übergroße Ergebnisse.</summary>
    public int MaxTextCharacters { get; set; } = ContentLimits.MaxOcrTextCharacters;
    /// <summary>3.500 Pixel an der längsten Seite sind ein gewählter Kompromiss zwischen Lesbarkeit und Speicherbedarf, kein gemessener Optimalwert.</summary>
    public int RenderDimension { get; set; } = 3500;
    /// <summary>25 Millionen Pixel lassen große Scans zu und begrenzen ihre Entpackung im OCR-Werkzeug.</summary>
    public int MaxImagePixels { get; set; } = 25_000_000;
}
