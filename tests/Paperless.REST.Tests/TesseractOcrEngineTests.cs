using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Paperless.Infrastructure.Ocr;

namespace Paperless.REST.Tests;

public sealed class TesseractOcrEngineTests
{
    [Fact]
    public async Task ExtractAsync_reads_text_from_a_docx_without_calling_ocr_tools()
    {
        var engine = CreateEngine();

        var result = await engine.ExtractAsync(CreateDocx(
            "<w:document xmlns:w=\"urn:word\"><w:body><w:p><w:r><w:t>Native document text</w:t></w:r></w:p></w:body></w:document>"),
            CancellationToken.None);

        Assert.Equal("Native document text", result.Text);
        Assert.Equal("native", result.Language);
    }

    [Fact]
    public async Task ExtractAsync_reads_text_from_an_odt_without_calling_ocr_tools()
    {
        var engine = CreateEngine();

        var result = await engine.ExtractAsync(CreateOdt(
            "<office:document-content xmlns:office=\"urn:office\" xmlns:text=\"urn:text\"><office:body><office:text><text:p>Native ODT text</text:p></office:text></office:body></office:document-content>"),
            CancellationToken.None);

        Assert.Equal("Native ODT text", result.Text);
        Assert.Equal("native", result.Language);
    }

    [Theory]
    [InlineData("UTF-8")]
    [InlineData("UTF-16")]
    public async Task ExtractAsync_reads_plain_text_files(string encodingName)
    {
        var encoding = Encoding.GetEncoding(encodingName);
        var engine = CreateEngine();

        var result = await engine.ExtractAsync(encoding.GetPreamble().Concat(encoding.GetBytes("Digital text document")).ToArray(),
            CancellationToken.None);

        Assert.Equal("Digital text document", result.Text);
        Assert.Equal("native", result.Language);
    }

    [Fact]
    public async Task ExtractAsync_rejects_a_docx_that_exceeds_the_text_limit()
    {
        var engine = CreateEngine(maxTextCharacters: 8);

        var exception = await Assert.ThrowsAsync<Paperless.Application.Exceptions.OcrException>(() =>
            engine.ExtractAsync(CreateDocx(
                "<w:document xmlns:w=\"urn:word\"><w:body><w:p><w:r><w:t>Text exceeding limit</w:t></w:r></w:p></w:body></w:document>"),
                CancellationToken.None));

        Assert.Equal("OcrTextLimitExceeded", exception.Code);
    }

    private static TesseractOcrEngine CreateEngine(int maxTextCharacters = 1_000_000) =>
        new(Options.Create(new OcrOptions
        {
            TesseractPath = "not-installed",
            PdfInfoPath = "not-installed",
            PdfToPpmPath = "not-installed",
            PdfToTextPath = "not-installed",
            MaxTextCharacters = maxTextCharacters
        }), NullLogger<TesseractOcrEngine>.Instance);

    private static byte[] CreateDocx(string documentXml)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("word/document.xml");
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write(documentXml);
        }
        return buffer.ToArray();
    }

    private static byte[] CreateOdt(string contentXml)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("mimetype").Open(), new UTF8Encoding(false)))
                writer.Write("application/vnd.oasis.opendocument.text");
            using (var writer = new StreamWriter(archive.CreateEntry("content.xml").Open(), new UTF8Encoding(false)))
                writer.Write(contentXml);
        }
        return buffer.ToArray();
    }
}
