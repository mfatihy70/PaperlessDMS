using Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<Db>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Db")));
builder.Services.AddInfrastructure(builder.Configuration).AddScoped<DocumentRepository>().AddScoped<DocumentService>();
var app = builder.Build();

// Creates the schema on first start (switch to EF migrations if the model has to evolve)
using (var scope = app.Services.CreateScope()) scope.ServiceProvider.GetRequiredService<Db>().Database.EnsureCreated();

// Translate layer exceptions into HTTP status codes in one place
app.Use(async (ctx, next) =>
{
    try { await next(ctx); }
    catch (Exception e)
    {
        var (status, message) = e switch
        {
            ValidationException => (400, e.Message),
            StorageException or QueueException or SearchException or HttpRequestException => (503, "A backend service is unavailable."),
            _ => (500, "Unexpected error.")
        };
        app.Logger.LogError(e, "{Method} {Path} failed", ctx.Request.Method, ctx.Request.Path);
        await Results.Problem(message, statusCode: status).ExecuteAsync(ctx);
    }
});

var api = app.MapGroup("/api/documents");
api.MapGet("", (DocumentRepository repo) => repo.All());
api.MapGet("search", (string q, DocumentService s) => s.Search(q));
api.MapGet("{id:guid}", async (Guid id, DocumentRepository repo) =>
    await repo.Find(id) is { } d ? Results.Ok(d) : Results.NotFound());
api.MapPost("", async (IFormFile file, [FromForm] string? title, [FromForm] int? categoryId, DocumentService s) =>
{
    using var buffer = new MemoryStream();
    await file.CopyToAsync(buffer);
    var doc = await s.Upload(title, Path.GetFileName(file.FileName), buffer.ToArray(), categoryId);
    app.Logger.LogInformation("Uploaded document {Id}", doc.Id);
    return Results.Created($"/api/documents/{doc.Id}", doc);
}).DisableAntiforgery(); // no cookies or login, so there is nothing to forge
api.MapPut("{id:guid}", async (Guid id, Update u, DocumentService s) =>
    await s.Update(id, u.Title, u.CategoryId) is { } d ? Results.Ok(d) : Results.NotFound());
api.MapDelete("{id:guid}", async (Guid id, DocumentService s) =>
    await s.Delete(id) ? Results.NoContent() : Results.NotFound());
// Original PDF: shown inline for the preview, as attachment with ?download=true
api.MapGet("{id:guid}/file", async (Guid id, bool? download, DocumentRepository repo, IStorage storage) =>
    await repo.Find(id) is { } d
        ? Results.File(await storage.Get(id), "application/pdf", download == true ? d.FileName : null)
        : Results.NotFound());
api.MapGet("{id:guid}/text", async (Guid id, ISearch search) => Results.Ok(new { text = await search.Text(id) }));

var categories = app.MapGroup("/api/categories");
categories.MapGet("", (DocumentRepository repo) => repo.Categories());
categories.MapPost("", (CategoryInput c, DocumentService s) => s.SaveCategory(null, c.Name, c.Description));
categories.MapPut("{id:int}", async (int id, CategoryInput c, DocumentService s) =>
    await s.SaveCategory(id, c.Name, c.Description) is { } saved ? Results.Ok(saved) : Results.NotFound());
categories.MapDelete("{id:int}", async (int id, DocumentService s) =>
    await s.DeleteCategory(id) ? Results.NoContent() : Results.NotFound());
app.Run();

record Update(string Title, int? CategoryId);
record CategoryInput(string Name, string? Description);
