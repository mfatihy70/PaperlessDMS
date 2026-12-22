using System.Diagnostics;
using Core;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddInfrastructure(builder.Configuration).AddSingleton<IOcr, Tesseract>().AddSingleton<OcrHandler>();
builder.Services.AddHostedService(p => ActivatorUtilities.CreateInstance<QueueWorker<OcrJob>>(p,
    Queues.Ocr, (Func<OcrJob, Task>)p.GetRequiredService<OcrHandler>().Handle));
builder.Build().Run();

/// <summary>Ghostscript renders each PDF page to an image, Tesseract reads it.</summary>
class Tesseract : IOcr
{
    public async Task<string> Read(byte[] pdf)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var input = Path.Combine(dir.FullName, "in.pdf");
            await File.WriteAllBytesAsync(input, pdf);
            await Run("gs", "-q", "-dSAFER", "-dBATCH", "-dNOPAUSE", "-sDEVICE=pnggray", "-r300",
                $"-sOutputFile={dir.FullName}/page-%04d.png", input);
            var pages = new List<string>();
            foreach (var page in dir.GetFiles("page-*.png").OrderBy(f => f.Name))
                pages.Add(await Run("tesseract", page.FullName, "stdout", "-l", "eng+deu"));
            return string.Join("\n", pages);
        }
        finally { dir.Delete(true); }
    }

    private static async Task<string> Run(string tool, params string[] args)
    {
        using var p = Process.Start(new ProcessStartInfo(tool, args) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var output = p.StandardOutput.ReadToEndAsync(); // read both pipes to avoid a deadlock
        var error = p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        return p.ExitCode == 0 ? await output : throw new OcrException($"{tool} failed: {await error}");
    }
}
