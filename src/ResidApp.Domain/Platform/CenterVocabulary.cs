namespace ResidApp.Domain.Platform;

/// <summary>
/// Los pocos términos que cambian según el servicio del centro del ámbito activo (ADR 0017, fase 3; ADR 0020, punto 20). Es el único sitio donde se escriben: las vistas llaman aquí y no llevan condicionales
/// repartidos, para que el día que haya traducciones se sustituya solo esta clase. «Residente» no cambia (decisión de Orlando, 2026-11-19). Sin servicios conocidos, es el vocabulario de una Residencia.
/// En un centro con varios servicios, lo que habla del centro entero dice «el centro»; lo que habla de una persona sigue el servicio de su unidad (los métodos con <c>unitService</c>) y, si no se conoce,
/// «el centro».
/// </summary>
public static class CenterVocabulary
{
    private enum Wording { Residence, DayCenter, Center }

    private static Wording OfCenter => CurrentCenterService.Services switch
    {
        [CenterServiceType.CentroDeDia] => Wording.DayCenter,
        [_, _, ..] => Wording.Center,
        _ => Wording.Residence,
    };

    private static Wording OfUnit(CenterServiceType? unitService) => unitService switch
    {
        CenterServiceType.Residencia => Wording.Residence,
        CenterServiceType.CentroDeDia => Wording.DayCenter,
        null => OfCenter,
        _ => throw new ArgumentOutOfRangeException(nameof(unitService), unitService, null),
    };

    private static string Pick(Wording wording, string residence, string dayCenter, string center) => wording switch
    {
        Wording.Residence => residence,
        Wording.DayCenter => dayCenter,
        Wording.Center => center,
        _ => throw new ArgumentOutOfRangeException(nameof(wording), wording, null),
    };

    /// <summary>«la residencia», «el centro de día» o, con varios servicios, «el centro», para dentro de una frase.</summary>
    public static string TheService => Pick(OfCenter, "la residencia", "el centro de día", "el centro");

    /// <summary>«fuera de la residencia», «fuera del centro de día» o «fuera del centro».</summary>
    public static string OutsideTheService => OutsideTheServiceOf(null);

    /// <summary>Lo mismo para una persona, según el servicio de su unidad actual; sin él, según el centro (ADR 0020, punto 20).</summary>
    public static string OutsideTheServiceOf(CenterServiceType? unitService) => Pick(OfUnit(unitService), "fuera de la residencia", "fuera del centro de día", "fuera del centro");

    /// <summary>Igual, con la inicial en mayúscula, para empezar una frase.</summary>
    public static string TheServiceStart => Pick(OfCenter, "La residencia", "El centro de día", "El centro");

    /// <summary>Cabecera de la columna de ubicación del historial del residente: un Centro de Día no tiene habitaciones ni plazas.</summary>
    public static string UnitAndPlaceHeading => UnitAndPlaceHeadingOf(null);

    /// <summary>Lo mismo para una persona, según el servicio de su unidad actual.</summary>
    public static string UnitAndPlaceHeadingOf(CenterServiceType? unitService) => HasRooms(unitService) ? "Unidad (y habitación o plaza)" : "Unidad";

    /// <summary>Lo que cambia un traslado dentro del centro.</summary>
    public static string TransferChanges => TransferChangesOf(null);

    /// <summary>Lo mismo para una persona, según el servicio de su unidad actual.</summary>
    public static string TransferChangesOf(CenterServiceType? unitService) =>
        HasRooms(unitService) ? "de unidad dentro del centro, o de habitación o plaza dentro de su unidad" : "de unidad dentro del centro";

    /// <summary>Si las personas de una unidad de ese servicio tienen habitación y plaza (ADR 0020, puntos 20 y 22). Sin servicio de la unidad (no se conoce o no hay unidad), manda el centro: solo una
    /// Residencia de un único servicio afirma que las hay; en un Centro de Día o en un centro con varios servicios no se avisa de que falta una que quizá no exista.</summary>
    public static bool HasRooms(CenterServiceType? unitService) => OfUnit(unitService) switch
    {
        Wording.Residence => true,
        Wording.DayCenter => false,
        Wording.Center => false,
        _ => throw new ArgumentOutOfRangeException(nameof(unitService), unitService, null),
    };
}
