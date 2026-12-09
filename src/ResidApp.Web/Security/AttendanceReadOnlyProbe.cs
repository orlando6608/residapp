using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Web.Security;

/// <summary>Si la asistencia del centro se abre solo para consultar, o no, o no se ha podido saber.</summary>
public enum AttendanceReadOnlyState
{
    /// <summary>No aplica: el centro ofrece Centro de Día (la asistencia es la de siempre), o nunca tuvo la asistencia encendida, o el perfil no la consulta.</summary>
    NotApplicable,

    /// <summary>El centro ya no ofrece Centro de Día pero tuvo la asistencia encendida: lo anotado se consulta, no se anota ni se cambia nada (ADR 0020, punto 8).</summary>
    ReadOnly,

    /// <summary>No se ha podido leer el servicio del centro o su asistencia: no se sabe si hay algo que consultar.</summary>
    Unread,
}

/// <summary>
/// Dice, una vez por petición, si la asistencia del centro del ámbito activo se abre en solo consulta (B3a, ADR 0020 punto 8): el centro ya no ofrece Centro de Día pero la asistencia llegó a encenderse. Solo
/// Administración, Enfermería y Medicina la consultan así (el Auxiliar anotaba y ya no tiene nada que anotar). Se pregunta solo si el centro no ofrece Centro de Día: con el servicio, la asistencia es la de siempre y
/// no se hace ninguna lectura más. Un fallo de lectura no se confunde con «no hay»: es <see cref="AttendanceReadOnlyState.Unread"/>. La base de datos vuelve a comprobarlo en cada operación.
/// </summary>
public sealed class AttendanceReadOnlyProbe(AttendanceApplicationService attendance)
{
    private Task<AttendanceReadOnlyState>? state;

    public Task<AttendanceReadOnlyState> ReadAsync(HttpContext context) => state ??= ReadCoreAsync(context);

    private async Task<AttendanceReadOnlyState> ReadCoreAsync(HttpContext context)
    {
        if (CurrentCenterService.Offers(CenterServiceType.CentroDeDia)
            || ActiveProfileScopeCookie.Read(context.Request) is not { Profile: SystemProfile.Administracion or SystemProfile.Enfermeria or SystemProfile.Medicina } scope)
        {
            return AttendanceReadOnlyState.NotApplicable;
        }

        // Con el servicio sin leer no se sabe si el centro lo ofrece: no se sigue (el aviso general del Inicio ya lo dice).
        if (UnreadCenterData.TypeUnread(context))
        {
            return AttendanceReadOnlyState.Unread;
        }

        var result = await attendance.ReadCenterAsync(scope.ProfileScopeId, CenterId.From(scope.CenterId), context.RequestAborted);
        if (result.Ok)
        {
            return result.Value!.Number > 0 && !result.Value.DayCenter ? AttendanceReadOnlyState.ReadOnly : AttendanceReadOnlyState.NotApplicable;
        }

        return result.Error!.Code == ApplicationFailureCode.AccessDenied ? AttendanceReadOnlyState.NotApplicable : AttendanceReadOnlyState.Unread;
    }
}
