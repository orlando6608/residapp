using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Shared;

namespace ResidApp.Web.Models;

/// <summary>Traslado del residente (script 0040). UnidadOrigenId es la unidad en la que estaba al abrir el formulario y OperacionId el
/// identificador del traslado, para que un reenvío no lo repita. Ubicacion es «r:{habitación}» o «p:{plaza}» de la unidad de destino.</summary>
public sealed class TransferResidentFormModel
{
    public Guid ResidenteId { get; set; }

    public Guid UnidadOrigenId { get; set; }

    public Guid OperacionId { get; set; }

    [Required(ErrorMessage = "Elige la unidad de destino.")]
    [Display(Name = "Unidad de destino")]
    public Guid? UnidadDestinoId { get; set; }

    [Display(Name = "Habitación o plaza en la unidad (opcional)")]
    public string? Ubicacion { get; set; }

    public (Guid? RoomId, Guid? PlaceId)? ParseLocation() => CreateResidentFormModel.ParseLocation(Ubicacion);
}

/// <summary>Units o Locations a null: no se han podido leer (no es lo mismo que no tener ninguna). Service es el de la unidad actual del residente, si se conoce.</summary>
public sealed record TransferResidentViewModel(
    ResidentId ResidentId, string DisplayName, string UnitName, TransferResidentFormModel Form, IReadOnlyList<SelectListItem>? Units,
    IReadOnlyList<LocationOption>? Locations, ResidApp.Domain.Platform.CenterServiceType? Service = null,
    IReadOnlyDictionary<Guid, ResidApp.Domain.Platform.CenterServiceType>? UnitServices = null)
{
    /// <summary>El servicio de la unidad de destino, si se conoce.</summary>
    public ResidApp.Domain.Platform.CenterServiceType? DestinationService(Guid? unitId) =>
        unitId is { } id && UnitServices is not null && UnitServices.TryGetValue(id, out var service) ? service : null;

    /// <summary>El aviso de cambio de servicio solo sale si el residente y las unidades ofrecen más de un servicio.</summary>
    public bool OffersServiceNotice => Service is not null && UnitServices is not null && UnitServices.Values.Any(s => s != Service);
}

/// <summary>Los textos del traslado, comunes a Administración y a Enfermería con permiso.</summary>
public static class TransferTexts
{
    /// <summary>El aviso informativo, sin bloquear, cuando el destino es de otro servicio (ADR 0020, punto 9): dice qué cambia en la aplicación; no habla de informar a la persona ni a su familia, que es cosa del centro. Nulo si no cambia de servicio.</summary>
    public static string? ServiceChangeNotice(ResidApp.Domain.Platform.CenterServiceType from, ResidApp.Domain.Platform.CenterServiceType to) => (from, to) switch
    {
        (ResidApp.Domain.Platform.CenterServiceType.Residencia, ResidApp.Domain.Platform.CenterServiceType.CentroDeDia) =>
            "La unidad de destino es de Centro de Día. La persona pasa a contar en «Asistencia» (si el centro la tiene activada): aparece en «Sin pauta» hasta que se anote su pauta; una pauta anterior no vuelve a valer. Deja de tener habitación y plaza, y sus comunicados a la familia salen con el horario del Centro de Día.",
        (ResidApp.Domain.Platform.CenterServiceType.CentroDeDia, ResidApp.Domain.Platform.CenterServiceType.Residencia) =>
            "La unidad de destino es de Residencia. Su pauta y sus ausencias programadas dejan de contar en «Asistencia» (no se borran). Puedes elegir habitación o plaza; si no, queda en «Ubicación pendiente». Sus comunicados a la familia salen con el horario de la Residencia.",
        (ResidApp.Domain.Platform.CenterServiceType.Residencia, ResidApp.Domain.Platform.CenterServiceType.Residencia) => null,
        (ResidApp.Domain.Platform.CenterServiceType.CentroDeDia, ResidApp.Domain.Platform.CenterServiceType.CentroDeDia) => null,
        _ => throw new ArgumentOutOfRangeException(nameof(to), to, null),
    };

    public static string Success(TransferResidentResult result) =>
        "Residente trasladado."
        + (result.OpenEventsMoved > 0
            ? $" {result.OpenEventsMoved} {(result.OpenEventsMoved == 1 ? "episodio abierto pasa" : "episodios abiertos pasan")} a la unidad de destino."
            : string.Empty)
        + (result.BaselineDraftCancelled ? " Se canceló el borrador de basal: se rehace en la unidad de destino." : string.Empty);

    public static string Failure(ApplicationFailure error) => error.Code switch
    {
        ApplicationFailureCode.Conflict =>
            "El residente ya no está donde lo veías, esa plaza está ocupada o el traslado ya se hizo. Revisa la ficha y vuelve a intentarlo.",
        ApplicationFailureCode.InvalidInput =>
            "Revisa el destino: tiene que ser una unidad activa de tu ámbito, con una habitación o plaza disponibles de esa unidad, y algo tiene que cambiar.",
        _ => error.Message,
    };
}
