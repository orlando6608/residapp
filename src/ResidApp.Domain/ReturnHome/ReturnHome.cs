using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using ResidApp.Domain.Accounts;
using ResidApp.Shared;

namespace ResidApp.Domain.ReturnHome;

// Regreso a casa del Centro de Día, fase 5d (ADR 0021; script 0130). La forma de los datos y el tope están también en la base de datos; aquí viven las reglas que dependen del perfil.

/// <summary>Cómo vuelve a casa una persona: lista cerrada (CJ, 5.2), sin «otro» y sin valor por defecto. Sin fila se lee «No consta».</summary>
public enum ReturnMode
{
    [Code("TRANSPORTE_CENTRO")] [Display(Name = "Transporte del centro")] TransporteCentro,
    [Code("EMPRESA")] [Display(Name = "Una empresa de transporte")] Empresa,
    [Code("FAMILIA")] [Display(Name = "Con su familia")] Familia,
    [Code("SOLO")] [Display(Name = "Se va sin acompañante")] Solo,
}

/// <summary>Las dos funciones, cada una con su interruptor por centro (ADR 0021, punto 1).</summary>
public enum ReturnHomeFunction
{
    [Code("COMO_VUELVE")] [Display(Name = "Cómo vuelve")] ComoVuelve,
    [Code("RESTRICCION_ENTREGA")] [Display(Name = "Restricción de entrega")] RestriccionEntrega,
}

public static partial class ReturnHomeRules
{
    public const string InvalidCode = "REGRESO_INVALID";
    public const string NameInvalidCode = "REGRESO_NAME_INVALID";
    public const string DisabledCode = "REGRESO_DISABLED";
    public const string ConflictCode = "REGRESO_REVISION_CONFLICT";
    public const string NeedsDayUnitCode = "REGRESO_FUNCTION_NEEDS_DAY_UNIT";
    public const string NotInDayUnitCode = "REGRESO_NOT_IN_DAY_UNIT";
    public const string LimitCode = "REGRESO_RESTRICTION_LIMIT";
    public const string DuplicateNameCode = "REGRESO_NAME_DUPLICATE";
    public const string RestrictionGoneCode = "REGRESO_RESTRICTION_INVALID";
    public const string DeclarationRequiredCode = "REGRESO_DECLARATION_REQUIRED";

    /// <summary>Valor propuesto, sin validar por CJ (ADR 0021, punto 3). La base lo vuelve a exigir.</summary>
    public const int MaxRestrictions = 5;

    public const int MaxNameLength = 60;

    /// <summary>Quién ve cómo vuelve cada persona (ADR 0021, punto 5): ni Medicina, ni Dirección, ni la familia.</summary>
    public static bool CanRead(SystemProfile profile) =>
        profile is SystemProfile.Administracion or SystemProfile.Enfermeria or SystemProfile.Auxiliar;

    /// <summary>Fijar cómo vuelve y anotar una restricción: Administración y Enfermería.</summary>
    public static bool CanWrite(SystemProfile profile) => profile is SystemProfile.Administracion or SystemProfile.Enfermeria;

    /// <summary>Retirar una restricción o borrar un nombre: solo Administración (quitar una protección es lo peligroso).</summary>
    public static bool CanRemove(SystemProfile profile) => profile == SystemProfile.Administracion;

    /// <summary>Apagada la función, la restricción solo la ve Administración, para retirarla y atender derechos (ADR 0021, punto 6).</summary>
    public static bool CanSeeRestriction(SystemProfile profile, bool active) => active ? CanRead(profile) : CanRemove(profile);

    /// <summary>El nombre tal como se guarda: sin espacios en los extremos, de 2 a 60 caracteres y solo letras, espacio, guion, apóstrofo, punto y punto medio, para que no quepan un DNI, un teléfono
    /// ni un motivo. La misma regla que la base (CK_rrn_nombre).</summary>
    public static string ValidateName(string? name)
    {
        // Normalizado: una tilde pegada como carácter aparte cuenta como la letra con tilde. Solo signos no es un nombre.
        var trimmed = (name ?? string.Empty).Trim().Normalize();
        return trimmed.Length is >= 2 and <= MaxNameLength && NamePattern().IsMatch(trimmed) && trimmed.Any(char.IsLetter)
            ? trimmed
            : throw new DomainValidationException(NameInvalidCode);
    }

    [GeneratedRegex(@"^[-A-Za-zÀ-ÖØ-öø-ſ·'’ .]+\z")]
    private static partial Regex NamePattern();
}
