using ResidApp.Application.Ports;

namespace ResidApp.Web.Models;

/// <summary>El aviso del cierre al suspender (script 0142) en el Inicio de Enfermería o de Medicina: Items a null es que no se ha podido leer (la vista lo dice,
/// no lo calla). Controller es el del perfil, para enlazar a su historial del residente.</summary>
public sealed record AvisosSuspensionModel(IReadOnlyList<SuspensionClosureNotice>? Items, string Controller);

public static class SuspensionClosureDisplay
{
    /// <summary>Cuántos episodios cerró la suspensión y cuántos no se habían llegado a valorar, en una frase.</summary>
    public static string Closed(SuspensionClosureNotice item) => (item.EventsClosed, item.NeverAssessed) switch
    {
        (1, 0) => "Se cerró 1 episodio.",
        (1, _) => "Se cerró 1 episodio, que no se había llegado a valorar.",
        (var closed, 0) => $"Se cerraron {closed} episodios.",
        (var closed, 1) => $"Se cerraron {closed} episodios; 1 no se había llegado a valorar.",
        (var closed, var never) => $"Se cerraron {closed} episodios; {never} no se habían llegado a valorar.",
    };
}
