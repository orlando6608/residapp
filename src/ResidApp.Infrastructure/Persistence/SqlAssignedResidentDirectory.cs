using Dapper;
using ResidApp.Application.Ports;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Domain.Scheduling;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Traduce el listado de "residentes asignados" del vertical Auxiliar (AUX-01). El predicado replica
/// exactamente el mismo criterio residente+ubicación+unidad que SqlAuthorizationEvidenceProvider aplica
/// para un único residente (ambitos_perfil_residente vigente + ubicación actual dentro de una unidad
/// concedida al ámbito), para que un residente nunca aparezca en esta lista sin poder abrirse luego en
/// AUX-02/AUX-03, ni al revés.
/// </summary>
public sealed class SqlAssignedResidentDirectory(SqlConnectionFactory connections) : IAssignedResidentDirectory
{
    public Task<IReadOnlyList<AssignedResidentSummary>> ListAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
        ListAsync(profileScopeId, centerId, null, ct);

    public async Task<IReadOnlyList<AssignedResidentSummary>> ListAsync(
        Guid profileScopeId, CenterId centerId, DayShiftOccurrence? shift, CancellationToken ct = default)
    {
        // «Hoy» es el día del centro: el cierre cotidiano cuenta entre su medianoche y la siguiente, no entre las de UTC.
        // Con un turno del día (script 0148), en las unidades de residencia cuenta el cierre apuntado a ese turno, lo haya registrado quien lo haya registrado:
        // el de noche no se reinicia a medianoche y la tarde no ve cerrado lo de la mañana. Un cierre se apunta a su turno mientras está en curso o lo está el
        // siguiente, así que cabe entre el día en que empezó y los dos siguientes: la cota deja usar el índice por fecha.
        var today = CenterTime.Today;
        var todayStart = CenterTime.StartOfDayUtc(today, CenterTime.Zone);
        var tomorrowStart = CenterTime.StartOfDayUtc(today.AddDays(1), CenterTime.Zone);
        using var connection = await connections.OpenAsync(ct);
        var rows = await connection.QueryAsync<Row>(new CommandDefinition("""
            SELECT resident.id AS ResidentId, resident.nombre_visible AS DisplayName, unit.id AS UnitId, unit.nombre_visible AS UnitName,
                   CAST(CASE WHEN current_baseline.residente_id IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS TieneBasalVigente,
                   CAST(CASE WHEN closure_today.id IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS CerradoHoy,
                   room.nombre_visible AS RoomName, place.nombre_visible AS PlaceName, photo.actualizada_en AS PhotoUpdatedAt,
                   unit.tipo_de_servicio AS ServiceCode,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.suspensiones_residente suspension WHERE suspension.residente_id = resident.id
                                             AND suspension.centro_id = profile.centro_id AND suspension.finalizada_en IS NULL) THEN 1 ELSE 0 END AS BIT) AS AusenciaTemporal
              FROM dbo.ambitos_perfil profile
              JOIN dbo.ambitos_perfil_unidad unit_scope ON unit_scope.ambito_perfil_id = profile.id
                   AND unit_scope.centro_id = profile.centro_id AND unit_scope.revocado_en IS NULL
              JOIN dbo.unidades unit ON unit.id = unit_scope.unidad_id AND unit.centro_id = profile.centro_id AND unit.estado = 'ACTIVE'
              JOIN dbo.ambitos_perfil_residente resident_scope ON resident_scope.ambito_perfil_id = profile.id
                   AND resident_scope.centro_id = profile.centro_id AND resident_scope.revocado_en IS NULL
              JOIN dbo.residentes resident ON resident.id = resident_scope.residente_id
                   AND resident.centro_id = profile.centro_id AND resident.estado = 'ACTIVE'
              JOIN dbo.intervalos_ubicacion_residente location ON location.residente_id = resident.id
                   AND location.centro_id = profile.centro_id AND location.unidad_id = unit.id AND location.vigente_hasta IS NULL
              LEFT JOIN dbo.habitaciones room ON room.id = location.habitacion_id AND room.centro_id = location.centro_id
              LEFT JOIN dbo.plazas place ON place.id = location.plaza_id AND place.centro_id = location.centro_id
              LEFT JOIN dbo.fotos_residente photo ON photo.residente_id = resident.id AND photo.centro_id = profile.centro_id
              LEFT JOIN dbo.basales_vigentes_residente current_baseline ON current_baseline.residente_id = resident.id
                   AND current_baseline.centro_id = profile.centro_id
              OUTER APPLY (
                  SELECT TOP 1 cc.id
                    FROM dbo.cierres_cotidianos_residente cc
                   WHERE cc.residente_id = resident.id AND cc.centro_id = profile.centro_id
                     AND ((@ShiftId IS NOT NULL AND unit.tipo_de_servicio <> 'CENTRO_DE_DIA'
                           AND cc.turno_id = @ShiftId AND cc.turno_fecha = @ShiftDate AND cc.ocurrido_en >= @ShiftFrom AND cc.ocurrido_en < @ShiftTo)
                       OR ((@ShiftId IS NULL OR unit.tipo_de_servicio = 'CENTRO_DE_DIA')
                           AND cc.ocurrido_en >= @TodayStart AND cc.ocurrido_en < @TomorrowStart))
              ) closure_today
             WHERE profile.id = @ProfileScopeId AND profile.centro_id = @CenterId
               AND profile.perfil_codigo = 'AUXILIAR' AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
             ORDER BY resident.nombre_visible
            """, new
            {
                ProfileScopeId = profileScopeId, CenterId = centerId.Value, TodayStart = todayStart, TomorrowStart = tomorrowStart,
                ShiftId = shift?.ShiftId, ShiftDate = shift?.Date.ToDateTime(TimeOnly.MinValue),
                ShiftFrom = shift is null ? (DateTime?)null : CenterTime.StartOfDayUtc(shift.Date, CenterTime.Zone),
                ShiftTo = shift is null ? (DateTime?)null : CenterTime.StartOfDayUtc(shift.Date.AddDays(3), CenterTime.Zone),
            }, cancellationToken: ct));

        return rows
            .Select(row => new AssignedResidentSummary(
                ResidentId.From(row.ResidentId), row.DisplayName, UnitId.From(row.UnitId), row.UnitName,
                row.TieneBasalVigente, row.CerradoHoy, row.RoomName, row.PlaceName, Utc(row.PhotoUpdatedAt),
                row.ServiceCode is { } code ? EnumCode.ParseCode<CenterServiceType>(code) : null,
                row.AusenciaTemporal))
            .ToList();
    }

    private sealed record Row(
        Guid ResidentId, string DisplayName, Guid UnitId, string? UnitName, bool TieneBasalVigente, bool CerradoHoy,
        string? RoomName, string? PlaceName, DateTime? PhotoUpdatedAt, string? ServiceCode, bool AusenciaTemporal);

    private static DateTimeOffset? Utc(DateTime? value) => value is { } at ? new(at, TimeSpan.Zero) : null;
}
