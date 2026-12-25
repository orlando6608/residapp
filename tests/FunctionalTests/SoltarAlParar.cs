using System.Reflection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Primitives;

namespace ResidApp.FunctionalTests;

/// <summary>
/// Una pasada completa arranca cerca de 700 copias de la aplicación y cada una se quedaba en memoria después de parada: casi 9 GB en un solo proceso (2026-12-25). Las sujetaban
/// temporizadores que ASP.NET no apaga, porque en producción la aplicación dura lo que el proceso, y basta uno. Aquí se quitan dos: el que vigila los ficheros estáticos, que
/// nadie cambia durante las pruebas, y el del límite de peticiones, al que solo se llega por campos privados de ASP.NET. El tercero, el de HttpClient, y la lista de copias
/// los trata <see cref="ResidentsFlowTests.WebAppFactory"/>. Si una versión nueva de .NET cambia estas piezas, lo dice <see cref="CopiasEnMemoriaTests"/>.
/// </summary>
internal sealed class SoltarAlParar(IWebHostEnvironment environment, IHostApplicationLifetime lifetime) : IStartupFilter
{
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        environment.WebRootFileProvider = new SinVigilancia(environment.WebRootFileProvider);
        app.Use(pipeline =>
        {
            lifetime.ApplicationStopped.Register(() => StopRateLimiter(pipeline));
            return pipeline;
        });
        next(app);
    };

    // Cada paso de la aplicación guarda el siguiente en un campo: se recorren todos hasta dar con el que lleva el límite de peticiones.
    private static void StopRateLimiter(RequestDelegate pipeline)
    {
        var pending = new Stack<RequestDelegate>([pipeline]);
        while (pending.TryPop(out var step))
        {
            foreach (var field in step.Target?.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) ?? [])
            {
                switch (field.GetValue(step.Target))
                {
                    case RequestDelegate next: pending.Push(next); break;
                    case PartitionedRateLimiter<HttpContext> limiter: limiter.Dispose(); break;
                }
            }
        }
    }

    private sealed class SinVigilancia(IFileProvider files) : IFileProvider
    {
        public IDirectoryContents GetDirectoryContents(string subpath) => files.GetDirectoryContents(subpath);

        public IFileInfo GetFileInfo(string subpath) => files.GetFileInfo(subpath);

        public IChangeToken Watch(string filter) => NullChangeToken.Singleton;
    }
}
