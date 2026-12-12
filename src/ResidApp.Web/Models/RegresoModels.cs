using ResidApp.Application.Ports;
using ResidApp.Domain.ReturnHome;
using ResidApp.Shared;

namespace ResidApp.Web.Models;

/// <summary>Lo que se ve al abrir a una persona. <paramref name="Person"/> nulo = no se ha podido leer: se dice y no se ofrece cambiar nada.</summary>
public sealed record RegresoPersonaViewModel(Guid ResidentId, ReturnHomePerson? Person, SystemProfile Profile, string? Error)
{
    public bool CanSetMode => Person is { ShowsHowReturns: true, HowReturnsActive: true } && ReturnHomeRules.CanWrite(Profile);
    public bool CanAddRestriction => Person is { ShowsRestriction: true, RestrictionActive: true } && ReturnHomeRules.CanWrite(Profile);
    public bool CanRemoveRestriction => ReturnHomeRules.CanRemove(Profile);
    public bool AtLimit => Person is not null && Person.Restrictions.Count >= ReturnHomeRules.MaxRestrictions;
}

public sealed record RegresoAjustesViewModel(ReturnHomeCenterState State, string? Error);

/// <summary>Los textos en español del regreso a casa que comparten varias vistas.</summary>
public static class RegresoDisplay
{
    public const string Unread =
        "No se ha podido cargar cómo vuelve cada persona ni las restricciones de entrega. Vuelve a intentarlo. Hasta que se cargue, consulta con Administración antes de entregar.";

    public static string Profile(SystemProfile profile) => profile switch
    {
        SystemProfile.Administracion => "Administración",
        SystemProfile.Enfermeria => "Enfermería",
        _ => EnumDisplay.Label(profile),
    };
}
