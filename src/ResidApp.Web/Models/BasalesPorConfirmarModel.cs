using ResidApp.Application.Ports;
using ResidApp.Shared;

namespace ResidApp.Web.Models;

/// <summary>Los basales a los que les toca la pregunta anual «¿Sigue igual?» (script 0145), en el Inicio de Enfermería: Items a null es que no se han podido
/// leer (la vista lo dice, no lo calla).</summary>
public sealed record BasalesPorConfirmarModel(IReadOnlyList<BaselineReviewDue>? Items)
{
    /// <summary>Hasta cuántos salen desplegados: un centro que firmó muchos basales la misma semana los tendría todos a la vez por delante de sus bandejas.</summary>
    public const int OpenUpTo = 3;
}

public static class BaselineReviewDisplay
{
    /// <summary>Desde cuándo vale el basal, en una frase: cuándo se firmó o, si ya se confirmó alguna vez, la última.</summary>
    public static string Since(BaselineReviewDue item) => item.LastConfirmedAt is { } confirmed
        ? $"Se confirmó por última vez el {CenterTime.Local(confirmed):d}."
        : $"Se firmó el {CenterTime.Local(item.SignedAt):d}.";
}
