using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Paperless.Application.Abstractions;
using Paperless.Application.Exceptions;

namespace Paperless.Infrastructure.Ocr;

/// <summary>Liest vorhandenen Text direkt und verwendet Tesseract für Scans. Zeit-, Größen- und Seitengrenzen begrenzen fremde Dokumente und externe Werkzeuge.</summary>
public sealed class TesseractOcrEngine(IOptions<OcrOptions> options, ILogger<TesseractOcrEngine> logger) : IOcrEngine
{
    /// <summary>Unter 32 Buchstaben/Ziffern wird ein zweiter Erkennungsmodus versucht. Das entspricht grob einem kurzen Satz und ist eine Heuristik, keine Qualitätsgarantie.</summary>
    private const int MinimumRecognizedCharacters = 32;
    /// <summary>4 Ki Zeichen pro Lesevorgang halten Zwischenpuffer klein und vermeiden zeichenweises Lesen.</summary>
    private const int ReadBufferCharacters = 4096;
    /// <summary>64 Ki Zeichen reichen für Werkzeug-Metadaten; darüber wird weiter geleert, aber nichts zusätzlich im Speicher gehalten.</summary>
    private const int MaxToolOutputCharacters = 65_536;
    /// <summary>20 Sekunden geben installierten Werkzeugen Zeit für die kurze Versions-/Sprachprüfung, ohne den Start unbegrenzt aufzuhalten.</summary>
    private const int DependencyCheckTimeoutSeconds = 20;
    /// <summary>Fünf Sekunden erlauben das Beenden eines abgebrochenen Werkzeugprozesses innerhalb der Reserve des OCR-Auftrags.</summary>
    private const int ToolShutdownTimeoutSeconds = 5;
    /// <summary>UTF-8 benötigt höchstens vier Bytes je Unicode-Zeichen; diese Formatgrenze begrenzt die Ergebnisdatei vor dem Einlesen.</summary>
    private const long MaxUtf8BytesPerCharacter = 4;
    /// <summary>XML-Markierungen brauchen mehr Platz als ihr Text. Faktor 16 ist ein großzügiger Startpuffer, der aufgeblähte Dokumentpakete trotzdem begrenzt.</summary>
    private const int XmlMarkupSizeFactor = 16;
    /// <summary>256 Zeichen reichen für die feste ODT-Medientypangabe; eine größere Paketdatei wird nicht als Kennung eingelesen.</summary>
    private const int MaxMimeTypeCharacters = 256;
    /// <summary>Zwei native Threads passen zum bestehenden Docker-CPU-Limit und lassen parallel laufenden Diensten Rechenzeit.</summary>
    private const int MaxNativeThreads = 2;
    /// <summary>Tesseract-Vorgabe: Modus 1 verwendet die LSTM-Erkennung.</summary>
    private const string LstmEngineMode = "1";
    /// <summary>Tesseract-Vorgabe: Modus 3 erkennt die Seitenaufteilung automatisch und ist der erste Versuch für normale Dokumentseiten.</summary>
    private const string AutomaticPageSegmentation = "3";
    /// <summary>Tesseract-Vorgabe: Modus 12 sucht verstreuten Text samt Ausrichtung; der zusätzliche Versuch hilft bei schlecht erkannten bzw. gedrehten Vorlagen.</summary>
    private const string SparseTextWithOrientation = "12";

    /// <summary>Bevorzugt eingebetteten PDF- bzw. Office-Text. Gescannte Seiten werden einzeln erkannt; temporäre Dateien werden auch nach Fehlern aufgeräumt.</summary>
    public async Task<OcrExtraction> ExtractAsync(byte[] original, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.Value.TimeoutSeconds));
        var directory = Path.Combine(Path.GetTempPath(), $"paperless-ocr-{Guid.NewGuid():N}");
        try
        {
            var format = DetectFormat(original);
            logger.LogInformation("Texterkennung gestartet: Format {Format}, Größe {SizeBytes} Bytes.", format, original.Length);
            if (format is "docx" or "odt")
                return await ExtractOpenXmlTextAsync(original, format, timeout.Token);
            if (format == "txt")
                return ExtractPlainText(original);
            if (format != "pdf") ValidateImage(original, format);
            Directory.CreateDirectory(directory);
            var input = Path.Combine(directory, $"original.{format}");
            await File.WriteAllBytesAsync(input, original, timeout.Token);
            var pages = format == "pdf" ? await GetPageCountAsync(input, timeout.Token) : 1;
            if (format == "pdf")
            {
                var nativeOutput = Path.Combine(directory, "native-text.txt");
                await RequireSuccessAsync(options.Value.PdfToTextPath,
                    ["-layout", "-enc", "UTF-8", input, nativeOutput], timeout.Token);
                var nativeText = new StringBuilder();
                await AppendTextAsync(nativeOutput, nativeText, timeout.Token);
                if (ContainsRecognizedText(nativeText))
                    return LogExtraction(new OcrExtraction(nativeText.ToString().Trim(), pages, options.Value.Languages), "PDF-Text");
            }
            var text = new StringBuilder();
            for (var page = 1; page <= pages; page++)
            {
                var image = input;
                if (format == "pdf")
                {
                    var prefix = Path.Combine(directory, "page");
                    await RequireSuccessAsync(options.Value.PdfToPpmPath,
                        ["-f", page.ToString(CultureInfo.InvariantCulture), "-l", page.ToString(CultureInfo.InvariantCulture),
                         "-singlefile", "-scale-to", options.Value.RenderDimension.ToString(CultureInfo.InvariantCulture), "-gray", "-png", input, prefix], timeout.Token);
                    image = prefix + ".png";
                }
                var output = Path.Combine(directory, "recognized");
                await RequireSuccessAsync(options.Value.TesseractPath,
                    [image, output, "-l", options.Value.Languages, "--oem", LstmEngineMode, "--psm", AutomaticPageSegmentation, "txt"], timeout.Token);
                var recognizedText = output + ".txt";
                var recognizedCharacters = await CountRecognizedCharactersAsync(
                    recognizedText, MinimumRecognizedCharacters, timeout.Token);
                if (recognizedCharacters < MinimumRecognizedCharacters)
                {
                    // Bei sehr wenig erkanntem Text wird zusätzlich nach verstreuten und gedrehten Textstellen gesucht.
                    var sparseOutput = output + "-sparse";
                    await RequireSuccessAsync(options.Value.TesseractPath,
                        [image, sparseOutput, "-l", options.Value.Languages, "--oem", LstmEngineMode, "--psm", SparseTextWithOrientation, "txt"], timeout.Token);
                    var sparseText = sparseOutput + ".txt";
                    if (await CountRecognizedCharactersAsync(sparseText, recognizedCharacters + 1, timeout.Token) > recognizedCharacters)
                    {
                        File.Delete(recognizedText);
                        recognizedText = sparseText;
                    }
                    else
                    {
                        File.Delete(sparseText);
                    }
                }
                if (page > 1) text.Append("\n\n");
                await AppendTextAsync(recognizedText, text, timeout.Token);
                File.Delete(recognizedText);
                if (format == "pdf") File.Delete(image);
            }
            return LogExtraction(new OcrExtraction(text.ToString().Replace("\0", string.Empty).Trim(), pages, options.Value.Languages), "Tesseract");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new OcrException("OcrTimeout", "OCR exceeded its configured time limit. The job can be retried within the attempt limit.", true);
        }
        catch (Exception exception) when (exception is Win32Exception or IOException or UnauthorizedAccessException)
        {
            throw new OcrException("OcrUnavailable", "The OCR tools or temporary storage are currently unavailable.", true, exception);
        }
        catch (DecoderFallbackException exception)
        {
            throw new OcrException("InvalidDocument", "The OCR tool produced an unreadable text result.", false, exception);
        }
        catch (XmlException exception)
        {
            throw new OcrException("InvalidDocument", "The document text could not be read because its structure is invalid.", false, exception);
        }
        finally
        {
            try { if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("Temporäres OCR-Verzeichnis {Directory} konnte nicht entfernt werden ({FailureType}).", directory, exception.GetType().Name);
            }
        }
    }

    private OcrExtraction LogExtraction(OcrExtraction extraction, string source)
    {
        logger.LogInformation("Texterkennung abgeschlossen: Quelle {Source}, {PageCount} Seiten, {CharacterCount} Zeichen.", source, extraction.PageCount, extraction.Text.Length);
        return extraction;
    }

    internal async Task ValidateDependenciesAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(DependencyCheckTimeoutSeconds));
        var languages = await RequireSuccessAsync(options.Value.TesseractPath, ["--list-langs"], timeout.Token);
        var installed = languages.Split('\n').Select(line => line.Trim()).ToHashSet(StringComparer.Ordinal);
        if (options.Value.Languages.Split('+').Any(language => !installed.Contains(language)))
            throw new InvalidOperationException("Configured OCR languages are not installed. Install their Tesseract language data or change Ocr:Languages.");
        await RequireSuccessAsync(options.Value.PdfInfoPath, ["-v"], timeout.Token);
        await RequireSuccessAsync(options.Value.PdfToPpmPath, ["-v"], timeout.Token);
        await RequireSuccessAsync(options.Value.PdfToTextPath, ["-v"], timeout.Token);
        logger.LogInformation("OCR-Werkzeuge verfügbar; Sprachen {Languages}, höchstens {MaxPages} Seiten, Zeitlimit {TimeoutSeconds} Sekunden.",
            options.Value.Languages, options.Value.MaxPages, options.Value.TimeoutSeconds);
    }

    private async Task<int> GetPageCountAsync(string input, CancellationToken cancellationToken)
    {
        var info = await RequireSuccessAsync(options.Value.PdfInfoPath, ["-enc", "UTF-8", input], cancellationToken);
        if (Regex.IsMatch(info, @"^Encrypted:\s+yes\b", RegexOptions.Multiline | RegexOptions.CultureInvariant))
            throw new OcrException("EncryptedDocument", "Encrypted PDFs are not supported for OCR. Upload an unencrypted original.", false);
        // Die tatsächliche Seitenzahl folgt nach fremden Metadaten wie einem mehrzeiligen Titel.
        var matches = Regex.Matches(info, @"^Pages:\s+(\d+)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant);
        var match = matches.Count > 0 ? matches[^1] : Match.Empty;
        if (!match.Success || !int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var pages) || pages < 1)
            throw new OcrException("InvalidDocument", "The PDF page count could not be determined.", false);
        if (pages > options.Value.MaxPages)
            throw new OcrException("OcrPageLimitExceeded", "The PDF exceeds the configured OCR page limit.", false);
        return pages;
    }

    private async Task AppendTextAsync(string path, StringBuilder target, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        if (stream.Length > MaxUtf8BytesPerCharacter * options.Value.MaxTextCharacters)
            throw TextLimitExceeded();
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
        var buffer = new char[ReadBufferCharacters];
        int count;
        while ((count = await reader.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (target.Length + count > options.Value.MaxTextCharacters) throw TextLimitExceeded();
            target.Append(buffer, 0, count);
        }
        if (target.Length > options.Value.MaxTextCharacters) throw TextLimitExceeded();
    }

    private static OcrException TextLimitExceeded() =>
        new("OcrTextLimitExceeded", "The recognized text exceeds the configured result limit.", false);

    private static async Task<int> CountRecognizedCharactersAsync(string path, int stopAt, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
        var buffer = new char[ReadBufferCharacters];
        var recognized = 0;
        int count;
        while ((count = await reader.ReadAsync(buffer, cancellationToken)) > 0)
        {
            for (var index = 0; index < count; index++)
            {
                if (char.IsLetterOrDigit(buffer[index]) && ++recognized >= stopAt) return recognized;
            }
        }
        return recognized;
    }

    /// <summary>Erkennt Inhalte anhand ihrer Dateikennung. Die festen Bytes und Positionen bei PNG/JPEG sind Formatvorgaben und keine frei gewählten Grenzwerte.</summary>
    private static string DetectFormat(byte[] bytes)
    {
        var data = bytes.AsSpan();
        if (data.StartsWith("%PDF-"u8)) return "pdf";
        if (data.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) return "png";
        if (data.StartsWith(new byte[] { 255, 216, 255 })) return "jpg";
        if (data.StartsWith(new byte[] { 0x50, 0x4b, 0x03, 0x04 }))
        {
            try
            {
                using var archive = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
                if (archive.GetEntry("word/document.xml") is not null) return "docx";
                if (archive.GetEntry("content.xml") is not null &&
                    archive.GetEntry("mimetype") is { Length: <= MaxMimeTypeCharacters } mimeType)
                {
                    using var reader = new StreamReader(mimeType.Open(), Encoding.ASCII);
                    var mime = new char[MaxMimeTypeCharacters];
                    var count = reader.ReadBlock(mime, 0, mime.Length);
                    if (new string(mime, 0, count) == "application/vnd.oasis.opendocument.text") return "odt";
                }
            }
            catch (InvalidDataException exception)
            {
                throw new OcrException("InvalidDocument", "The document package is damaged and cannot be read.", false, exception);
            }
        }
        if (IsPlainText(bytes)) return "txt";
        throw new OcrException("UnsupportedDocumentFormat", "Text extraction supports PDF, DOCX, ODT, text, PNG and JPEG originals. The uploaded original remains available for download.", false);
    }

    /// <summary>Liest nur Textbestandteile aus DOCX/ODT und verbietet externe XML-Verweise. Eine eigene Grenze verhindert übergroße entpackte Inhalte.</summary>
    private async Task<OcrExtraction> ExtractOpenXmlTextAsync(byte[] original, string format, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(original, writable: false);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        var entries = format == "docx"
            ? archive.Entries.Where(entry =>
                entry.FullName == "word/document.xml" ||
                Regex.IsMatch(entry.FullName, @"^word/(header|footer|footnotes|endnotes)\d*\.xml$", RegexOptions.CultureInvariant))
                .OrderBy(entry => entry.FullName == "word/document.xml" ? 0 : 1)
            : archive.Entries.Where(entry => entry.FullName == "content.xml");
        var selectedEntries = entries.ToArray();
        if (selectedEntries.Length == 0)
            throw new OcrException("InvalidDocument", "The document package contains no readable text content.", false);

        var maxXmlBytes = (long)options.Value.MaxTextCharacters * XmlMarkupSizeFactor;
        if (selectedEntries.Sum(entry => entry.Length) > maxXmlBytes)
            throw TextLimitExceeded();

        var text = new StringBuilder();
        foreach (var entry in selectedEntries)
        {
            await using var entryStream = entry.Open();
            using var reader = XmlReader.Create(entryStream, new XmlReaderSettings
            {
                Async = true,
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = maxXmlBytes
            });
            while (await reader.ReadAsync())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (format == "docx" && reader.NodeType == XmlNodeType.Element)
                {
                    if (reader.LocalName == "t")
                        AppendWithinLimit(text, await reader.ReadElementContentAsStringAsync());
                    else if (reader.LocalName == "tab")
                        AppendWithinLimit(text, "\t");
                    else if (reader.LocalName == "br")
                        AppendWithinLimit(text, "\n");
                }
                else if (format == "odt" && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA)
                {
                    AppendWithinLimit(text, reader.Value);
                }

                if (reader.NodeType == XmlNodeType.EndElement &&
                    (reader.LocalName is "p" or "h" or "tr"))
                    AppendWithinLimit(text, "\n");
                else if (format == "odt" && reader.NodeType == XmlNodeType.Element && reader.LocalName == "line-break")
                    AppendWithinLimit(text, "\n");
                else if (format == "odt" && reader.NodeType == XmlNodeType.Element && reader.LocalName == "tab")
                    AppendWithinLimit(text, "\t");
            }
            AppendWithinLimit(text, "\n");
        }

        return LogExtraction(new OcrExtraction(text.ToString().Trim(), 1, "native"), format);
    }

    private OcrExtraction ExtractPlainText(byte[] bytes)
    {
        string text;
        try
        {
            text = bytes.AsSpan().StartsWith(new byte[] { 0xff, 0xfe })
                ? new UnicodeEncoding(false, true, true).GetString(bytes, 2, bytes.Length - 2)
                : bytes.AsSpan().StartsWith(new byte[] { 0xfe, 0xff })
                    ? new UnicodeEncoding(true, true, true).GetString(bytes, 2, bytes.Length - 2)
                    : new UTF8Encoding(false, true).GetString(bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? bytes[3..] : bytes);
        }
        catch (DecoderFallbackException exception)
        {
            throw new OcrException("InvalidDocument", "The text document contains invalid character encoding.", false, exception);
        }
        if (text.Length > options.Value.MaxTextCharacters) throw TextLimitExceeded();
        return LogExtraction(new OcrExtraction(text.Trim(), 1, "native"), "Textdatei");
    }

    private static bool IsPlainText(byte[] bytes)
    {
        if (bytes.Length == 0) return false;
        if (bytes.AsSpan().StartsWith(new byte[] { 0xff, 0xfe }) ||
            bytes.AsSpan().StartsWith(new byte[] { 0xfe, 0xff })) return true;
        if (bytes.AsSpan().Contains((byte)0)) return false;
        try
        {
            var text = new UTF8Encoding(false, true).GetString(bytes);
            return text.All(character => !char.IsControl(character) || character is '\r' or '\n' or '\t' or '\f');
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private void AppendWithinLimit(StringBuilder target, string value)
    {
        if (target.Length + value.Length > options.Value.MaxTextCharacters) throw TextLimitExceeded();
        target.Append(value);
    }

    private static bool ContainsRecognizedText(StringBuilder text) =>
        text.ToString().Any(char.IsLetterOrDigit);

    private void ValidateImage(byte[] bytes, string format)
    {
        var dimensions = format == "png" && bytes.Length >= 33 && bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8)
            ? (Width: (long)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4)), Height: (long)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4)))
            : ReadJpegDimensions(bytes);
        if (dimensions.Width <= 0 || dimensions.Height <= 0)
            throw new OcrException("InvalidDocument", "The image dimensions could not be read.", false);
        if (dimensions.Width > options.Value.MaxImagePixels || dimensions.Height > options.Value.MaxImagePixels ||
            dimensions.Width * dimensions.Height > options.Value.MaxImagePixels)
            throw new OcrException("OcrImageLimitExceeded", "The original image exceeds the configured OCR pixel limit.", false);
    }

    private static (long Width, long Height) ReadJpegDimensions(byte[] bytes)
    {
        var offset = 2;
        while (offset + 4 <= bytes.Length)
        {
            if (bytes[offset++] != 0xff) break;
            while (offset < bytes.Length && bytes[offset] == 0xff) offset++;
            if (offset >= bytes.Length) break;
            var marker = bytes[offset++];
            if (marker is 0xda or 0xd9) break;
            if (marker is 0xd8 or >= 0xd0 and <= 0xd7 or 0x01) continue;
            if (offset + 2 > bytes.Length) break;
            var length = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset, 2));
            if (length < 2 || offset + length > bytes.Length) break;
            if (marker is >= 0xc0 and <= 0xcf and not (0xc4 or 0xc8 or 0xcc) && length >= 8)
                return (BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset + 5, 2)), BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(offset + 3, 2)));
            offset += length;
        }
        return (0, 0);
    }

    /// <summary>Startet das Werkzeug ohne Shell, liest beide Ausgaben gleichzeitig und beendet es bei Abbruch, damit keine Prozesse oder vollen Ausgabepuffer hängen bleiben.</summary>
    private async Task<string> RequireSuccessAsync(string executable, string[] arguments, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["LC_ALL"] = "C";
        start.Environment["OMP_THREAD_LIMIT"] = MaxNativeThreads.ToString(CultureInfo.InvariantCulture);
        using var process = new Process { StartInfo = start };
        logger.LogDebug("OCR-Werkzeug {Tool} wird gestartet.", Path.GetFileName(executable));
        process.Start();
        var stdout = DrainAsync(process.StandardOutput, cancellationToken);
        var stderr = DrainAsync(process.StandardError, cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
            var output = await stdout;
            await stderr;
            if (process.ExitCode != 0)
            {
                logger.LogWarning("OCR-Werkzeug {Tool} mit Fehlercode {ExitCode} beendet.", Path.GetFileName(executable), process.ExitCode);
                throw new OcrException("InvalidDocument", "The document could not be read by the OCR tools. Check whether it is damaged or password-protected.", false);
            }
            if (output.Truncated)
                throw new OcrException("InvalidDocument", "The OCR tool output exceeds the supported metadata limit.", false);
            logger.LogDebug("OCR-Werkzeug {Tool} erfolgreich beendet.", Path.GetFileName(executable));
            return output.Text;
        }
        catch
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
                using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(ToolShutdownTimeoutSeconds));
                await process.WaitForExitAsync(shutdown.Token);
            }
            // Beide Ausgabeströme auch bei Fehler oder Abbruch beenden; sonst können Leseaufgaben unbemerkt weiterlaufen.
            try { await Task.WhenAll(stdout, stderr); }
            catch (OperationCanceledException) { }
            throw;
        }
    }

    private static async Task<(string Text, bool Truncated)> DrainAsync(StreamReader reader, CancellationToken cancellationToken)
    {
        var captured = new StringBuilder();
        var buffer = new char[ReadBufferCharacters];
        var truncated = false;
        int count;
        while ((count = await reader.ReadAsync(buffer, cancellationToken)) > 0)
        {
            var remaining = MaxToolOutputCharacters - captured.Length;
            if (count > remaining) truncated = true;
            if (remaining > 0) captured.Append(buffer, 0, Math.Min(count, remaining));
        }
        return (captured.ToString(), truncated);
    }
}
