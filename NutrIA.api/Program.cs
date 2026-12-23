using System.Security.Claims;
using System.Text.Json;
using Google.GenAI;
using Google.GenAI.Types;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

// Gemini admite 20 MB por petición en total; 7,5 MB de foto son 10 MB en base64.
const int MaxPhotoBytes = 7_500_000;
string[] photoTypes = ["image/jpeg", "image/png", "image/webp", "image/gif"];

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddDbContext<NutriaDb>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("Nutria"),
    pg => pg.MigrationsHistoryTable("__EFMigrationsHistory", "nutria")));
builder.Services.AddIdentityApiEndpoints<IdentityUser>().AddEntityFrameworkStores<NutriaDb>();
builder.Services.AddAuthorization();
// Un reintento ante fallos pasajeros de Gemini; el 429 no, que de él se encarga el modelo de respaldo.
builder.Services.AddSingleton(_ => new Client(httpOptions: new HttpOptions
{
    RetryOptions = new HttpRetryOptions { Attempts = 2, InitialDelay = 1, HttpStatusCodes = [500, 502, 503, 504] },
}));
builder.Services.AddSingleton<MealAnalyzer>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

using (var scope = app.Services.CreateScope())
{
    scope.ServiceProvider.GetRequiredService<NutriaDb>().Database.Migrate();
}

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

// Registro cerrado: solo entran los correos de AllowedEmails; con la lista vacía, nadie.
var allowedEmails = app.Configuration.GetSection("AllowedEmails").Get<string[]>() ?? [];
app.MapIdentityApi<IdentityUser>().AddEndpointFilter(async (context, next) =>
    context.Arguments.OfType<RegisterRequest>().FirstOrDefault() is { } request
    && !allowedEmails.Contains(request.Email, StringComparer.OrdinalIgnoreCase)
        ? Results.Problem("El registro está cerrado.", statusCode: 403)
        : await next(context));

// date es el día local del teléfono: el servidor corre en UTC y no sabe la zona horaria del usuario.
app.MapPost("/meals", async (IFormFile photo, [FromForm] DateOnly date, [FromForm] string? notes, ClaimsPrincipal user, MealAnalyzer analyzer, NutriaDb db, ILogger<Program> log, CancellationToken ct) =>
{
    if (!photoTypes.Contains(photo.ContentType))
        return Results.Problem("La foto debe ser JPEG, PNG, WebP o GIF.", statusCode: 415);
    if (photo.Length is 0 or > MaxPhotoBytes)
        return Results.Problem("La foto debe pesar entre 1 byte y 7,5 MB.", statusCode: photo.Length == 0 ? 400 : 413);
    notes = notes?.Trim();
    if (notes?.Length > 500)
        return Results.Problem("La descripción no puede superar los 500 caracteres.", statusCode: 400);

    using var bytes = new MemoryStream();
    await photo.CopyToAsync(bytes, ct);

    MealEstimate? estimate;
    try
    {
        estimate = await analyzer.Analyze(bytes.ToArray(), photo.ContentType, notes, ct);
    }
    // ApiException, la base del SDK, hereda de HttpRequestException. Una cancelación sin que corte el cliente es el tope de MealAnalyzer.
    catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !ct.IsCancellationRequested)
    {
        log.LogError(e, "Falló el análisis de la foto");
        if (e is ApiException { StatusCode: 429 })
            return Results.Problem("Se agotó la cuota gratuita de la IA. Inténtalo más tarde.", statusCode: 429);
        if (e is ApiException { StatusCode: >= 500 } or OperationCanceledException)
            return Results.Problem("La IA está saturada. Inténtalo en unos minutos.", statusCode: 502);
        estimate = null;
    }

    if (estimate is null)
        return Results.Problem("La IA no pudo analizar la foto. Inténtalo de nuevo.", statusCode: 502);
    if (!estimate.IsFood)
        return Results.Problem("No se ve comida en la foto.", statusCode: 422);

    var meal = new Meal
    {
        UserId = user.FindFirstValue(ClaimTypes.NameIdentifier)!,
        EatenAt = DateTimeOffset.UtcNow,
        Date = date,
        Name = estimate.Name,
        Description = estimate.Description,
        Calories = estimate.Calories,
        ProteinG = estimate.ProteinG,
        CarbsG = estimate.CarbsG,
        FatG = estimate.FatG,
    };
    db.Meals.Add(meal);
    await db.SaveChangesAsync(ct);
    return Results.Ok(meal);
})
.Produces<Meal>()
.RequireAuthorization()
.DisableAntiforgery();

app.MapGet("/days/{date}", async (DateOnly date, ClaimsPrincipal user, NutriaDb db, CancellationToken ct) =>
{
    var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    var meals = await db.Meals.Where(m => m.UserId == userId && m.Date == date).OrderBy(m => m.EatenAt).ToListAsync(ct);
    return DaySummary.From(date, meals);
}).RequireAuthorization();

// El ping consulta la base para que Supabase no pause el proyecto.
app.MapGet("/health", async (NutriaDb db, CancellationToken ct) =>
{
    await db.Database.ExecuteSqlRawAsync("SELECT 1", ct);
    return Results.Ok();
});

app.Run();
