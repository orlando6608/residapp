using ResidApp.Web.Pregunta;

namespace ResidApp.Web.Models;

/// <summary>Lo que enseña la ayuda de uso: qué le falta a la pregunta, o la respuesta. Nunca lleva la pregunta.</summary>
public sealed record AyudaViewModel(string? Falta, RespuestaAyuda? Respuesta)
{
    public static readonly AyudaViewModel Vacia = new(null, null);
}
