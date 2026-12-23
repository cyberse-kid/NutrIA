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
        Assert.Equal(["gemini-3.8-flash", "gemini-3.6-flash"], models);
    }

    [Fact]
    public async Task No_usa_el_respaldo_ante_una_peticion_invalida()
    {
        List<string> models = [];

        await Assert.ThrowsAsync<ClientError>(() => Analyze(400, models));

        Assert.Equal(["gemini-3.8-flash"], models);
    }

    [Fact]
    public async Task Corta_al_agotar_el_tope()
    {
        List<string> models = [];

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Analyze(null, models, TimeSpan.FromSeconds(1)));

        Assert.Equal(["gemini-3.8-flash"], models);
    }

    // Gemini de mentira: gemini-3.8-flash responde con primaryStatus (null: no responde) y cualquier otro modelo con un plato.
    static async Task<(MealEstimate?, List<string>)> Analyze(int? primaryStatus, List<string>? models = null, TimeSpan? timeout = null)
    {
        models ??= [];
        await using var server = WebApplication.CreateSlimBuilder().Build();
        server.Urls.Add("http://127.0.0.1:0");
        server.Run(async context =>
        {
            var model = context.Request.Path.Value!.Split('/')[^1].Split(':')[0];
            models.Add(model);
            if (model == "gemini-3.8-flash" && primaryStatus is null)
                await Task.Delay(Timeout.Infinite, context.RequestAborted);
            context.Response.StatusCode = model == "gemini-3.8-flash" ? primaryStatus!.Value : 200;
            await context.Response.WriteAsJsonAsync<object>(context.Response.StatusCode == 200
                ? new { candidates = new[] { new { finishReason = "STOP", content = new { parts = new[] { new { text = """{"isFood":true,"name":"Arepa"}""" } } } } } }
                : new { error = new { code = primaryStatus, message = "fallo de prueba" } });
        });
        await server.StartAsync();

        // Todo explícito para no depender de las variables de entorno del PC.
        using var client = new Client(enterprise: false, apiKey: "clave-de-prueba", httpOptions: new HttpOptions { BaseUrl = server.Urls.Single() });
        var analyzer = new MealAnalyzer(client, NullLogger<MealAnalyzer>.Instance) { Timeout = timeout ?? TimeSpan.FromSeconds(30) };
        var estimate = await analyzer.Analyze([1], "image/jpeg", null, CancellationToken.None);
        return (estimate, models);
    }
}
