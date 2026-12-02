#:sdk Microsoft.NET.Sdk.Web
#:property PublishAot=false

// Sirve por HTTPS la prueba guiada (index.html, en «/») y la anterior (vieja.html, en «/vieja») para probarlas desde un móvil o una tablet
// de la misma red (ver README.md). Solo entrega esas dos páginas: no usa base de datos ni habla con ResidApp.
//   dotnet run tools/prueba-voz/servidor.cs                              (toda la red local, puerto 7443)
//   dotnet run tools/prueba-voz/servidor.cs -- https://localhost:7443    (solo este equipo)
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

var carpeta = Path.GetDirectoryName(EsteFichero())!;
var url = args.Length > 0 ? args[0] : "https://0.0.0.0:7443";

var builder = WebApplication.CreateBuilder();
builder.WebHost.UseUrls(url);
builder.Logging.SetMinimumLevel(LogLevel.Warning);
var app = builder.Build();

foreach (var (ruta, fichero) in new[] { ("/", "index.html"), ("/vieja", "vieja.html") })
{
    var pagina = Path.Combine(carpeta, fichero);
    app.MapGet(ruta, (HttpContext contexto) =>
    {
        contexto.Response.Headers.CacheControl = "no-store";
        return Results.File(pagina, "text/html; charset=utf-8");
    });
}

app.Lifetime.ApplicationStarted.Register(() =>
{
    var puerto = new Uri(url.Replace("0.0.0.0", "localhost")).Port;
    Console.WriteLine($"Escuchando en {url}. Para parar: Ctrl+C.");
    if (!url.Contains("0.0.0.0")) return;

    var direcciones = NetworkInterface.GetAllNetworkInterfaces()
        .Where(r => r.OperationalStatus == OperationalStatus.Up && r.GetIPProperties().GatewayAddresses.Count > 0)
        .SelectMany(r => r.GetIPProperties().UnicastAddresses)
        .Where(d => d.Address.AddressFamily == AddressFamily.InterNetwork);
    foreach (var direccion in direcciones)
        Console.WriteLine($"En el móvil o la tablet abre: https://{direccion.Address}:{puerto}/");
});

app.Run();

static string EsteFichero([CallerFilePath] string ruta = "") => ruta;
