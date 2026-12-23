using Google.GenAI;
using Google.GenAI.Types;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

public class MealAnalyzerTests
{
    [Fact]
    public async Task Usa_el_respaldo_si_el_modelo_principal_esta_saturado()
    {
        var (estimate, models) = await Analyze(503);

        Assert.Equal("Arepa", estimate?.Name);
        Assert.Equal(["gemini-3.5-flash-lite", "gemini-3.8-flash"], models);
    }

    [Fact]
    public async Task Llega_al_tercer_modelo_si_los_dos_primeros_no_tienen_cuota()
    {
        var (estimate, models) = await Analyze(429, failing: 2);

        Assert.Equal("Arepa", estimate?.Name);
        Assert.Equal(["gemini-3.5-flash-lite", "gemini-3.8-flash", "gemini-3.6-flash"], models);
    }

    [Fact]
    public async Task Propaga_el_error_si_fallan_todos_los_modelos()
    {
        List<string> models = [];

        await Assert.ThrowsAsync<ClientError>(() => Analyze(429, models, failing: 3));

        Assert.Equal(3, models.Count);
    }

    [Fact]
    public async Task No_usa_el_respaldo_ante_una_peticion_invalida()
    {
        List<string> models = [];

        await Assert.ThrowsAsync<ClientError>(() => Analyze(400, models));

        Assert.Equal(["gemini-3.5-flash-lite"], models);
    }

    [Fact]
    public async Task Pasa_al_siguiente_modelo_si_uno_no_responde()
    {
        var (estimate, models) = await Analyze(null, timeout: TimeSpan.FromSeconds(1));

        Assert.Equal("Arepa", estimate?.Name);
        Assert.Equal(["gemini-3.5-flash-lite", "gemini-3.8-flash"], models);
    }

    [Fact]
    public async Task Corta_si_no_responde_ningun_modelo()
    {
        List<string> models = [];

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Analyze(null, models, TimeSpan.FromSeconds(1), failing: 3));

        Assert.Equal(3, models.Count);
    }

    // Gemini de mentira: las primeras `failing` peticiones reciben status (null: sin respuesta) y las demás, un plato.
    static async Task<(MealEstimate?, List<string>)> Analyze(int? status, List<string>? models = null, TimeSpan? timeout = null, int failing = 1)
    {
        models ??= [];
        await using var server = WebApplication.CreateSlimBuilder().Build();
        server.Urls.Add("http://127.0.0.1:0");
        server.Run(async context =>
        {
            var model = context.Request.Path.Value!.Split('/')[^1].Split(':')[0];
            models.Add(model);
            var fails = models.Count <= failing;
            if (fails && status is null)
                await Task.Delay(Timeout.Infinite, context.RequestAborted);
            context.Response.StatusCode = fails ? status!.Value : 200;
            await context.Response.WriteAsJsonAsync<object>(context.Response.StatusCode == 200
                ? new { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text = """{"isFood":true,"name":"Arepa"}""" } } } } } }
                : new { error = new { code = status, message = "fallo de prueba" } });
        });
        await server.StartAsync();

        // Todo explícito para no depender de las variables de entorno del PC.
        using var client = new Client(enterprise: false, apiKey: "clave-de-prueba", httpOptions: new HttpOptions { BaseUrl = server.Urls.Single() });
        var analyzer = new MealAnalyzer(client, NullLogger<MealAnalyzer>.Instance) { ModelTimeout = timeout ?? TimeSpan.FromSeconds(30) };
        var estimate = await analyzer.Analyze([1], "image/jpeg", null, CancellationToken.None);
        return (estimate, models);
    }
}
