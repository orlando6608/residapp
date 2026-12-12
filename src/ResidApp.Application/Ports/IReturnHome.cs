using ResidApp.Domain.Accounts;
using ResidApp.Domain.ReturnHome;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

// Regreso a casa del Centro de Día, fase 5d (ADR 0021; script 0130). El almacén comprueba en cada operación, contra la base y nunca por la cookie, el ámbito activo, el servicio de Centro de Día, el
// interruptor de la función y el alcance sobre la persona (que esté ahora en una unidad de día). Los nombres de terceros solo salen al abrir a una persona, y abrirlos queda auditado.

/// <summary>Quién actúa: la cuenta, el ámbito y el perfil con el que entró.</summary>
public sealed record ReturnHomeActor(AccountId AccountId, Guid ProfileScopeId, SystemProfile Profile, CenterId CenterId);

/// <summary>Un interruptor. <paramref name="Number"/> es la versión que ve quien cambia (0 si nunca se tocó).</summary>
public sealed record ReturnHomeSwitch(bool Active, int Number)
{
    public bool EverOn => Number > 0;
}

public sealed record ReturnHomeCenterState(bool DayCenter, ReturnHomeSwitch HowReturns, ReturnHomeSwitch Restriction, IReadOnlyList<UnitId> ActiveDayUnits)
{
    public bool AnyActive => HowReturns.Active || Restriction.Active;
    public bool EverOn => HowReturns.EverOn || Restriction.EverOn;
}

/// <summary>Las confirmaciones al encender; las dos últimas solo cuentan para la restricción de entrega.</summary>
public sealed record ReturnHomeConfirmations(bool Informed, bool ImpactAssessment, bool Authority, bool Staff);

/// <summary>Una persona en la lista del día: sin ningún nombre de tercero. <paramref name="Mode"/> nulo = «No consta».</summary>
public sealed record ReturnHomeDayEntry(ResidentId ResidentId, ReturnMode? Mode, bool HasRestriction);

/// <summary>Lo que la lista del día enseña a quien la mira. Si una columna no se muestra, su dato no sale de la base.</summary>
public sealed record ReturnHomeDay(bool ShowsHowReturns, bool ShowsRestriction, IReadOnlyList<ReturnHomeDayEntry> Entries);

/// <summary>Una restricción vigente. <paramref name="Name"/> nulo = el nombre se ha suprimido.</summary>
public sealed record ReturnHomeRestriction(Guid Id, string? Name, DateOnly RegisteredOn, SystemProfile RegisteredBy);

/// <summary>Lo que se ve al abrir a una persona. <paramref name="ModeNumber"/> es el de la última versión (el que ve quien cambia), aunque sea de una etapa anterior y no valga.</summary>
public sealed record ReturnHomePerson(
    ResidentId ResidentId, string ResidentName, string? UnitName,
    bool ShowsHowReturns, bool HowReturnsActive, ReturnMode? Mode, DateOnly? ModeSince, int ModeNumber,
    bool ShowsRestriction, bool RestrictionActive, IReadOnlyList<ReturnHomeRestriction> Restrictions);

public interface IReturnHomeStore
{
    Task<ReturnHomeCenterState> ReadCenterAsync(ReturnHomeActor actor, CancellationToken ct = default);

    /// <summary>Solo Administración. Devuelve el número nuevo; si otra persona cambió antes, conflicto de versión.</summary>
    Task<int> SetFunctionAsync(
        ReturnHomeActor actor, ReturnHomeFunction function, int expectedNumber, bool enable, ReturnHomeConfirmations confirmations, CancellationToken ct = default);

    /// <summary>Las personas del alcance del actor que están ahora en una unidad de Centro de Día.</summary>
    Task<ReturnHomeDay> ListDayAsync(ReturnHomeActor actor, CancellationToken ct = default);

    /// <summary>Abre a una persona. Si se enseña la restricción de entrega, queda auditado (solo identificadores).</summary>
    Task<ReturnHomePerson> OpenPersonAsync(ReturnHomeActor actor, ResidentId residentId, CancellationToken ct = default);

    /// <summary>Si es igual a lo vigente, no hace nada y devuelve su número.</summary>
    Task<int> SetModeAsync(ReturnHomeActor actor, ResidentId residentId, int expectedNumber, ReturnMode mode, CancellationToken ct = default);

    Task<Guid> AddRestrictionAsync(ReturnHomeActor actor, ResidentId residentId, string name, CancellationToken ct = default);

    /// <summary>Solo Administración. Con <paramref name="eraseName"/>, además se borra el nombre en la misma operación.</summary>
    Task RemoveRestrictionAsync(ReturnHomeActor actor, ResidentId residentId, Guid restrictionId, bool eraseName, CancellationToken ct = default);

    /// <summary>Solo Administración: borra el nombre de una restricción vigente, que sigue vigente como «nombre suprimido».</summary>
    Task EraseNameAsync(ReturnHomeActor actor, ResidentId residentId, Guid restrictionId, CancellationToken ct = default);

    /// <summary>Solo el hecho, sin nombres, para el aviso del traslado (Administración y Enfermería, también con la función apagada).</summary>
    Task<bool> HasRestrictionAsync(ReturnHomeActor actor, ResidentId residentId, CancellationToken ct = default);
}
