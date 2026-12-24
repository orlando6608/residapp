using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ResidApp.IA;

/// <summary>
/// Pide a un modelo de texto de Mistral una respuesta con esquema para «Pregunta a ResidApp» (ADR 0023). Es el cliente propio de la página, como <see cref="PreguntaVoz"/>: su clave, la
/// dirección europea y nada del dictado. Solo usa <c>/v1/chat/completions</c>, que la retención cero cubre: ni agentes, ni conversaciones, ni ficheros. Manda las
/// instrucciones de <c>Prompts/</c> con textos de la documentación de uso y, aparte, la pregunta; no recibe la etiqueta ni la IP, así que no las puede mandar. El registro sigue la regla de
/// <see cref="MistralEnvio"/>: nunca el contenido.
/// </summary>
public sealed class PreguntaTexto(HttpClient http, IOptions<PreguntaTextoOptions> options, ILogger<PreguntaTexto> logger)
{
    private static readonly JsonSerializerOptions Lectura = new() { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// La respuesta del modelo a <paramref name="pregunta"/>, con las instrucciones del prompt <paramref name="instrucciones"/> (que también da nombre a la operación del
    /// registro) y el <paramref name="material"/>. Si <paramref name="redacta"/>, contesta el modelo que redacta y razona antes; si no, el que elige. Si no se puede, o no cumple el
    /// esquema, <see cref="InvalidOperationException"/> sin nada del contenido.
    /// </summary>
    public async Task<T> PedirAsync<T>(string instrucciones, string material, string pregunta, JsonObject esquema, bool redacta, CancellationToken ct) where T : class
    {
        var modelo = redacta ? options.Value.ModeloTexto : options.Value.ModeloElegir;
        var peticion = new JsonObject
        {
            ["model"] = modelo,
            ["temperature"] = 0,
            ["messages"] = new JsonArray(
                new JsonObject { ["role"] = "system", ["content"] = Prompt(instrucciones) + "\n\n" + material },
                new JsonObject { ["role"] = "user", ["content"] = pregunta }),
            ["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = instrucciones.Replace('-', '_'), ["strict"] = true, ["schema"] = esquema },
            },
        };
        if (redacta)
        {
            peticion["reasoning_effort"] = options.Value.Razonamiento;
        }

        var json = peticion.ToJsonString();

        var body = await MistralEnvio.EnviarAsync(
            http, logger, TimeSpan.FromMilliseconds(options.Value.EsperaReintentoMilisegundos), instrucciones, modelo, 0, "v1/chat/completions",
            () => new StringContent(json, Encoding.UTF8, "application/json"), ct);

        // Sin el mensaje del analizador: puede citar un trozo de la respuesta.
        T? respuesta;
        try
        {
            var contenido = Contenido(JsonNode.Parse(body)?["choices"]?[0]?["message"]?["content"]);
            respuesta = contenido is null ? null : JsonSerializer.Deserialize<T>(contenido, Lectura);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentOutOfRangeException)
        {
            respuesta = null;
        }

        return respuesta ?? throw new InvalidOperationException(MistralEnvio.NoDisponible);
    }

    /// <summary>El texto de la respuesta. Cuando el modelo razona, llega en trozos: lo que ha pensado (<c>thinking</c>), que se deja, y la respuesta (<c>text</c>).</summary>
    private static string? Contenido(JsonNode? contenido) => contenido is JsonArray trozos
        ? string.Concat(trozos.Where(t => t?["type"]?.GetValue<string>() == "text").Select(t => t!["text"]?.GetValue<string>()))
        : contenido?.GetValue<string>();

    private static string Prompt(string nombre)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"ResidApp.IA.Prompts.{nombre}.md")
            ?? throw new ArgumentException($"No existe el prompt incrustado «{nombre}».", nameof(nombre));
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
