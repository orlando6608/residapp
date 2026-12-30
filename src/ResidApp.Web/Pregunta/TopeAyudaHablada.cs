using System.Collections.Concurrent;
using ResidApp.Shared;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// El tope diario de preguntas habladas de cada centro (ADR 0025, apartado 9): <see cref="Clave"/>, 200 por defecto. Cuenta antes de enviar nada a Mistral. Como
/// <see cref="TopeDiario"/>, vive en memoria y se pierde al reiniciar; uno que no se pierda pide un script y queda para antes de un centro real (decisión de Orlando, 2026-12-30).
/// </summary>
public sealed class TopeAyudaHablada(TimeProvider clock, IConfiguration configuration)
{
    public const string Clave = "IA:Ayuda:AlDiaPorCentro";

    private readonly ConcurrentDictionary<CenterId, TopeDiario> _centros = new();

    public bool Reservar(CenterId centro) => _centros.GetOrAdd(centro, _ => new TopeDiario(clock, configuration, Clave, 200)).Reservar();
}
