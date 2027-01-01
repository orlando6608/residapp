using System.Net.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>Los ficheros con datos de residentes (los de importar y la foto) están solo en la memoria del servidor mientras se atiende la petición (ADR 0010): sin decirle
/// otra cosa, ASP.NET pasa a un fichero temporal los de más de 64 KB. El del dictado lo mira <see cref="DictadoCambioTests"/>. Sin otras pruebas a la vez, que también pueden crear temporales.</summary>
[Collection(RegistroTecnicoSinParalelismo.Name)]
public class SubidasEnMemoriaTests(WebAppFactory factory) : IClassFixture<WebAppFactory>
{
    private const int Megabyte = 1024 * 1024;

    [Theory]
    [InlineData("/Administracion/ImportarAnalizar", "Fichero", 5 * Megabyte)]
    [InlineData("/Administracion/ImportarVistaPrevia", "Fichero", 5 * Megabyte)]
    [InlineData("/Administracion/ImportarEjecutar", "Fichero", 5 * Megabyte)]
    [InlineData("/Administracion/ExportarPlantillaAnalizar", "Fichero", 5 * Megabyte)]
    [InlineData("/Administracion/ExportarPlantillaGuardar", "Fichero", 5 * Megabyte)]
    // Más de 1 MB se rechaza, pero la petición se admite hasta 20 MB: es la foto tal cual de la cámara, que tampoco debe pasar por el disco.
    [InlineData("/FotoResidente/Guardar", "Form.Foto", 19 * Megabyte)]
    public async Task ElFicheroLlegaEntero_YNoSeEscribeNingunTemporal(string path, string field, int size)
    {
        // Un temporal de ASP.NET a propósito: dice en qué carpeta los escribe y demuestra que aquí se verían.
        using var control = new FileBufferingReadStream(new MemoryStream(new byte[2]), memoryThreshold: 1);
        await control.CopyToAsync(Stream.Null);
        string[] Temporales() => Directory.GetFiles(Path.GetDirectoryName(control.TempFileName)!, "ASPNETCORE_*.tmp");
        string[] antes = [];
        string[]? nuevos = null;
        long recibidos = 0;
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.Configure<MvcOptions>(options =>
            options.Filters.Add(new AlRecibirFicheros(files => (nuevos, recibidos) = ([.. Temporales().Except(antes)], files.Single().Length))))));
        var client = app.CreateClient();
        (await SesionTests.PostLoginAsync(client, (await SesionTests.SeedAccountAsync()).Subject)).EnsureSuccessStatusCode();
        using var form = new MultipartFormDataContent
        {
            { new StringContent(SesionTests.ExtractValue(await client.GetStringAsync("/Administracion/Importar"), "__RequestVerificationToken")), "__RequestVerificationToken" },
            { new ByteArrayContent(new byte[size]), field, "fichero.bin" },
        };
        antes = Temporales();
        Assert.Contains(control.TempFileName, antes);

        await client.PostAsync(path, form);

        Assert.Equal(size, recibidos);
        Assert.Empty(nuevos!);
    }

    /// <summary>Mira los ficheros con el formulario ya leído y antes de que la acción haga nada con ellos.</summary>
    private sealed class AlRecibirFicheros(Action<IFormFileCollection> mirar) : IActionFilter
    {
        public void OnActionExecuting(ActionExecutingContext context)
        {
            if (context.HttpContext.Request is { HasFormContentType: true, Form.Files: { Count: > 0 } files })
            {
                mirar(files);
            }
        }

        public void OnActionExecuted(ActionExecutedContext context)
        {
        }
    }
}
