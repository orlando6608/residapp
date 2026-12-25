using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ResidApp.IA;
using ResidApp.Web.Models;
using ResidApp.Web.Pregunta;

// Prueba de precisión de las respuestas con IA de «Pregunta a ResidApp» (ADR 0023). Llama a Mistral de verdad, con preguntas inventadas y la documentación de uso. Desde la raíz:
//   dotnet run --project tools/PruebaPregunta [-- <texto del id> <otro texto>…]   (sin nada, todos)
//   dotnet run --project tools/PruebaPregunta -- --documentos <fichero>           (sin llamar a Mistral: escribe lo que se puede mandar de los otros tres documentos, para repasarlo)
// Con PREGUNTA_MODELO=<modelo> y PREGUNTA_RAZONA=<low|medium|high> se compara otro ajuste al redactar; la página solo usa los de PreguntaTextoOptions.ModelosParaRedactar.
// La clave es la de la página, en ~/.residapp/clave-mistral-pregunta.txt: ni se imprime ni se guarda. Ver tools/PruebaPregunta/README.md.

var raiz = Directory.GetCurrentDirectory();

// Los documentos se leen como en la web: el Manual es una vista, y hace falta lo que las dibuja.
var web = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = Path.Combine(raiz, "src/ResidApp.Web"), WebRootPath = "wwwroot" });
web.Logging.ClearProviders();
web.Services.AddControllersWithViews().AddApplicationPart(typeof(RespondedorIa).Assembly);
web.Services.AddSingleton<DocumentosUsuario>();
await using var app = web.Build();
var documentos = app.Services.GetRequiredService<DocumentosUsuario>();
var apartados = await documentos.ApartadosAsync();
if (args is ["--documentos", var salida])
{
    File.WriteAllText(salida, string.Join("\n", apartados.Select(a =>
        $"\n######## {a.Codigo}: {a.Titulo} ({a.Detalle}) [{a.Temas}]\n{string.Join("\n", a.Trozos.Select(t => (t.EsTitulo ? "\n### " : "") + t.Texto))}")));
    Console.WriteLine($"{apartados.Count} apartados, {apartados.Sum(a => a.Largo)} caracteres.");
    return 0;
}

var casos = JsonSerializer.Deserialize<List<Caso>>(File.ReadAllText(Path.Combine(raiz, "tools/PruebaPregunta/casos.json")), new JsonSerializerOptions(JsonSerializerDefaults.Web))!
    .Where(c => args.Length == 0 || args.Any(a => c.Id.Contains(a, StringComparison.OrdinalIgnoreCase))).ToList();
var clave = File.ReadAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".residapp", "clave-mistral-pregunta.txt")).Trim();

var guia = GuiaCatalogo.Cargar(Path.Combine(raiz, "src/ResidApp.Web/Guia"));
var buscador = new BuscadorGuia(guia);
var respondedor = new RespondedorIa(guia, buscador, documentos);
// Todo el texto de los documentos, para comprobar que lo que la respuesta pone entre comillas (un aviso, un campo) existe. La negrita la comprueba el propio motor.
var documentacion = Normal(string.Join("\n", Directory.EnumerateFiles(Path.Combine(raiz, "src/ResidApp.Web/Guia"), "*.json")
    .Select(f => string.Join("\n", Textos(JsonDocument.Parse(File.ReadAllText(f)).RootElement)))) + "\n" + string.Join("\n", guia.Perfiles.Select(p => p.Titulo + "\n" + p.NombreEnPantalla))
    + "\n" + string.Join("\n", apartados.SelectMany(a => a.Trozos).Select(t => t.Texto)));

// Con PREGUNTA_DETALLE=<fichero>, cada frase con las líneas en que se apoya, para repasarla (son preguntas inventadas, y los documentos están en este repositorio público).
using var http = new HttpClient(new Detalle(Environment.GetEnvironmentVariable("PREGUNTA_DETALLE"))) { BaseAddress = new Uri(PreguntaVozOptions.Direccion), Timeout = TimeSpan.FromSeconds(new PreguntaTextoOptions().TiempoEsperaSegundos) };
http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", clave);
// Los mismos tiempos que en la página: lo que allí se dejaría por tardar, aquí también cuenta como fallo.
var opciones = Options.Create(new PreguntaTextoOptions { ApiKey = clave });
opciones.Value.ModeloTexto = Environment.GetEnvironmentVariable("PREGUNTA_MODELO") ?? opciones.Value.ModeloTexto;
opciones.Value.Razonamiento = Environment.GetEnvironmentVariable("PREGUNTA_RAZONA") ?? opciones.Value.Razonamiento;
// Solo los fallos y los reintentos: el registro del cliente no lleva contenido.
using var registros = LoggerFactory.Create(b => b.AddSimpleConsole(o => o.SingleLine = true).AddFilter((_, nivel) => nivel >= LogLevel.Warning));
var ia = new PreguntaTexto(http, opciones, registros.CreateLogger<PreguntaTexto>());

// De cuatro en cuatro, y cada resultado según llega. Con más a la vez se llega al límite de peticiones por minuto de Mistral (18 para el modelo que redacta).
var cerrojo = new Lock();
var mal = 0;
var total = Stopwatch.StartNew();
await Parallel.ForEachAsync(casos, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (caso, ct) =>
{
    var reloj = Stopwatch.StartNew();
    RespondedorIa.Respuesta? respuesta = null;
    List<string> problemas;
    try
    {
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(opciones.Value.TiempoTotalSegundos));
        respuesta = await respondedor.ResponderAsync(ia, caso.Pregunta, null, limite.Token);
        problemas = Problemas(caso, respuesta);
    }
    catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
    {
        problemas = ["FALLO: " + ex.Message];
    }

    lock (cerrojo)
    {
        mal += problemas.Count > 0 ? 1 : 0;
        Console.WriteLine($"\n{(problemas.Count == 0 ? "bien" : "MAL ")} {caso.Id} ({reloj.Elapsed.TotalSeconds:0.0} s): {caso.Pregunta}");
        if (respuesta is not null)
        {
            Console.WriteLine(respuesta.Encontrada ? $"  [{string.Join(", ", respuesta.Fichas.Select(f => f.Ficha.Codigo).Concat(respuesta.Citas.Select(c => c.Apartado.Codigo)))}] {respuesta.Texto.Replace("\n", "\n  ")}" : "  (no lo encuentra)");
        }

        problemas.ForEach(p => Console.WriteLine("  >> " + p));
    }
});

Console.WriteLine($"\n{casos.Count - mal} de {casos.Count} sin problemas, en {total.Elapsed.TotalSeconds:0} s. Lee también las respuestas: esto no ve una frase falsa.");
return mal == 0 ? 0 : 1;

List<string> Problemas(Caso caso, RespondedorIa.Respuesta r)
{
    var problemas = new List<string>();
    if (caso.Encontrada is { } debe && r.Encontrada != debe)
    {
        problemas.Add(debe ? "no la encuentra y debería" : "contesta y no debería");
    }

    if (!r.Encontrada)
    {
        return problemas;
    }

    var texto = Normal(r.Texto);
    problemas.AddRange((caso.Dice ?? []).Where(p => !Regex.IsMatch(texto, p, RegexOptions.IgnoreCase)).Select(p => $"no dice «{p}»"));
    problemas.AddRange((caso.NoDice ?? []).Where(p => Regex.IsMatch(texto, p, RegexOptions.IgnoreCase)).Select(p => $"dice «{p}»"));
    if (caso.Fichas is { Count: > 0 } fichas && !r.Fichas.Select(f => f.Ficha.Codigo).Concat(r.Citas.Select(c => c.Apartado.Codigo)).Any(fichas.Contains))
    {
        problemas.Add($"no cita ninguna de {string.Join(", ", fichas)}");
    }

    problemas.AddRange(Regex.Matches(r.Texto, "«(.+?)»").Select(m => m.Groups[1].Value.Trim(' ', '.', ':', ',', '…'))
        .Where(n => !documentacion.Contains(Normal(n), StringComparison.OrdinalIgnoreCase)).Distinct().Select(n => $"«{n}» no está en la documentación"));
    return problemas;
}

static string Normal(string texto) => Regex.Replace(texto.Replace("*", ""), @"\s+", " ");

static IEnumerable<string> Textos(JsonElement e) => e.ValueKind switch
{
    JsonValueKind.String => [e.GetString()!],
    JsonValueKind.Array => e.EnumerateArray().SelectMany(Textos),
    JsonValueKind.Object => e.EnumerateObject().SelectMany(p => Textos(p.Value)),
    _ => [],
};

/// <summary>Un caso: si la documentación lo contesta (o <c>null</c> si valen las dos cosas), lo que la respuesta tiene que decir y no puede decir (expresiones regulares) y las fichas o apartados de los que debe citar alguno.</summary>
internal sealed record Caso(string Id, string Pregunta, bool? Encontrada = true, List<string>? Dice = null, List<string>? NoDice = null, List<string>? Fichas = null);

/// <summary>Con un fichero, anota cada llamada para poder repasarla: lo que tarda, los tokens, lo que se elige y cada frase de la respuesta con las líneas en que se apoya.</summary>
internal sealed class Detalle(string? fichero) : DelegatingHandler(new SocketsHttpHandler { AllowAutoRedirect = false })
{
    private readonly Lock _cerrojo = new();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var reloj = Stopwatch.StartNew();
        var respuesta = await base.SendAsync(request, cancellationToken);
        if (fichero is not null)
        {
            var recibido = await respuesta.Content.ReadAsStringAsync(cancellationToken);
            var nota = $"== {reloj.Elapsed.TotalSeconds:0.0} s, {Nota(await request.Content!.ReadAsStringAsync(cancellationToken), recibido)}";
            lock (_cerrojo)
            {
                File.AppendAllText(fichero, nota + "\n");
            }
        }

        return respuesta;
    }

    private static string Nota(string enviado, string recibido)
    {
        try
        {
            var mensajes = JsonNode.Parse(enviado)!["messages"]!;
            var json = JsonNode.Parse(recibido)!;
            var contenido = json["choices"]![0]!["message"]!["content"]!;
            var texto = contenido is JsonArray trozos ? string.Concat(trozos.Where(t => (string?)t!["type"] == "text").Select(t => (string?)t!["text"])) : (string?)contenido;
            var nota = new StringBuilder($"{json["model"]}, tokens {json["usage"]!["prompt_tokens"]} (en caché {json["usage"]!["prompt_tokens_details"]?["cached_tokens"] ?? 0}) y {json["usage"]!["completion_tokens"]}: {mensajes[1]!["content"]}\n");
            if (JsonNode.Parse(texto!)!["frases"] is not JsonArray frases)
            {
                return nota.Append(texto).ToString();
            }

            var lineas = Regex.Matches((string)mensajes[0]!["content"]!, @"^\[(\d+)\] (.*)$", RegexOptions.Multiline).ToDictionary(m => int.Parse(m.Groups[1].Value), m => m.Value);
            foreach (var frase in frases)
            {
                nota.Append($"- {frase!["texto"]}\n{string.Concat(frase["lineas"]!.AsArray().Select(n => $"      {lineas.GetValueOrDefault((int)n!, $"[{n}] NO EXISTE")}\n"))}");
            }

            return nota.ToString();
        }
        catch (Exception ex) when (ex is JsonException or NullReferenceException or InvalidOperationException)
        {
            return "sin respuesta que leer: " + recibido;
        }
    }
}
