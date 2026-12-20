using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;

namespace ResidApp.Web.Models;

/// <summary>El aviso de las derivaciones de más de 24 horas sin cerrar (UnclosedReferral) en el Inicio de Enfermería o de Medicina: Items a null es
/// que no se han podido leer los protocolos urgentes (la vista lo dice, no lo calla). Controller es el del perfil, para enlazar a su protocolo.</summary>
public sealed record DerivacionesSinCerrarModel(IReadOnlyList<UrgentProtocolSummary>? Items, string Controller)
{
    /// <summary>De los protocolos urgentes activos del perfil, los que tienen la derivación firmada hace más de 24 horas, la más antigua primero.</summary>
    public static IReadOnlyList<UrgentProtocolSummary> Overdue(IReadOnlyList<UrgentProtocolSummary> protocols, DateTimeOffset now) =>
        protocols.Where(p => UnclosedReferral.IsOverdue(p.ReferralSignedAt, now)).OrderBy(p => p.ReferralSignedAt).ToList();
}
