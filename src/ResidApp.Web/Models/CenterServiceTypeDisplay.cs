using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Web.Models;

/// <summary>
/// El texto del tipo de servicio de un centro en pantalla (ADR 0017): el único sitio que lo escribe, para que todas las listas de centros digan lo mismo. Es siempre texto, no solo color. El centro reservado de
/// Plataforma no es un servicio y no lleva etiqueta (su tipo llega como null).
/// </summary>
public static class CenterServiceTypeDisplay
{
    public static string Label(CenterServiceType type) => type switch
    {
        CenterServiceType.Residencia => "Residencia",
        CenterServiceType.CentroDeDia => "Centro de Día",
        _ => type.ToString(),
    };

    /// <summary>La etiqueta única de los servicios de un centro, siempre en el mismo orden: «Residencia», «Centro de Día» o «Residencia y Centro de Día» (ADR 0020, punto 19). Vacía si no hay ninguno.</summary>
    public static string LabelOfServices(IEnumerable<CenterServiceType> services) => string.Join(" y ", services.Distinct().Order().Select(Label));

    /// <summary>La etiqueta, o vacío si no hay tipo (el centro de Plataforma).</summary>
    public static string LabelOrEmpty(CenterServiceType? type) => type is { } value ? Label(value) : "";

    /// <summary>El tipo de una fila de la constancia, por su código de base de datos.</summary>
    public static string LabelOfCode(string code) => EnumCode.TryParseCode<CenterServiceType>(code, out var type) ? Label(type) : code;

    /// <summary>Qué recoge una línea de la constancia de servicios y unidades de Plataforma (lista cerrada). El nombre de la unidad se escribe aparte.</summary>
    public static string HistoryKind(CenterServicesHistoryKind kind) => kind switch
    {
        CenterServicesHistoryKind.ServiceOrigin => "Alta del centro",
        CenterServicesHistoryKind.ServiceAdded => "Servicio añadido por petición del centro",
        CenterServicesHistoryKind.ServiceRemoved => "Servicio dado de baja por petición del centro",
        CenterServicesHistoryKind.ServiceCorrected => "Corrección de un error de alta",
        CenterServicesHistoryKind.UnitCreated => "Unidad creada",
        CenterServicesHistoryKind.UnitTypeCorrected => "Tipo de una unidad corregido",
        _ => kind.ToString(),
    };

    /// <summary>El motivo de una fila de la constancia: el alta o la corrección de un error de alta (lista cerrada, sin texto libre).</summary>
    public static string ReasonOfCode(string code) => code switch
    {
        "ALTA" or "ALTA_CENTRO" => "Alta del centro",
        "ERROR_DE_ALTA" => "Corrección de un error de alta",
        _ => code,
    };
}
