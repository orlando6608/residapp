using Dapper;
using ResidApp.Application.Ports;
using ResidApp.Domain.Families;
using ResidApp.Domain.Residents;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// ADM-01: las cifras del inicio de Administración, en una sola llamada de solo lectura. Residentes y autorizaciones parten de los residentes del
/// ámbito (<see cref="SqlAdministracionResidentDirectory.ScopedResidentsSelect"/>, la misma regla que la lista); la autorización vigente de cada vínculo es
/// su último cambio (el de mayor número) y un vínculo sin ningún cambio cuenta como pendiente de activar. Las solicitudes y las citas son de todo el
/// centro, como la bandeja y la agenda. Las fechas se guardan en UTC; «caducada» es una Activa con «válida hasta» anterior a hoy
/// (<c>FamilyAuthorization.Effective</c>). No lee nada clínico ni nombres.
/// </summary>
public sealed class SqlAdministrationOverview(SqlConnectionFactory connections) : IAdministrationOverviewReader
{
    /// <summary>Los residentes del ámbito (<c>@scoped</c>) y la autorización vigente de cada uno de sus vínculos (<c>@latest</c>): el último cambio, o ninguno si
    /// no se ha abierto. Los usan el inicio y los filtros «requiere atención» de la lista de residentes, para que cuenten lo mismo. Van en pasos aparte porque en
    /// una sola consulta la regla del ámbito se repetía por cada cifra y prepararla (no ejecutarla) tardaba unos 15 s en Azure dev. Son variables de tabla y no
    /// tablas temporales: con una temporal, SQL Server la vuelve a preparar al pasar de un centro pequeño a otro mayor.</summary>
    internal const string ScopedAuthorizationsTables = $"""
        DECLARE @scoped TABLE (ResidentId UNIQUEIDENTIFIER NOT NULL PRIMARY KEY);
        INSERT INTO @scoped (ResidentId)
        SELECT resident_in_scope.ResidentId FROM ({SqlAdministracionResidentDirectory.ScopedResidentsSelect}) resident_in_scope;

        DECLARE @latest TABLE (ResidentId UNIQUEIDENTIFIER NOT NULL, LinkId UNIQUEIDENTIFIER NOT NULL, StatusCode NVARCHAR(16) NULL, ValidUntil DATE NULL,
                               PRIMARY KEY (ResidentId, LinkId));
        INSERT INTO @latest (ResidentId, LinkId, StatusCode, ValidUntil)
        SELECT scoped.ResidentId, link.id, authorization_change.estado_codigo, authorization_change.valida_hasta
          FROM @scoped scoped
          JOIN dbo.residentes_familiares link ON link.residente_id = scoped.ResidentId AND link.centro_id = @CenterId
               AND link.desvinculado_en IS NULL
          LEFT JOIN dbo.familiares_autorizaciones_cambios authorization_change ON authorization_change.vinculo_id = link.id
               AND authorization_change.centro_id = link.centro_id
               AND authorization_change.numero = (SELECT MAX(previous.numero) FROM dbo.familiares_autorizaciones_cambios previous
                                                   WHERE previous.vinculo_id = link.id AND previous.centro_id = link.centro_id);
        """;

    /// <summary>Ubicación pendiente (CJ, tercera 4.1): sin habitación, o sin cama en una unidad que tiene camas configuradas (en las que no tienen,
    /// la cama es opcional). Solo en unidades de residencia (ADR 0020, punto 22): un Centro de Día no tiene habitaciones que asignar. Alias scoped.</summary>
    internal const string LocationPending = """
        EXISTS (SELECT 1 FROM dbo.intervalos_ubicacion_residente location
                 WHERE location.residente_id = scoped.ResidentId AND location.centro_id = @CenterId AND location.vigente_hasta IS NULL
                   AND EXISTS (SELECT 1 FROM dbo.unidades location_unit WHERE location_unit.id = location.unidad_id AND location_unit.centro_id = @CenterId AND location_unit.tipo_de_servicio = N'RESIDENCIA')
                   AND (location.habitacion_id IS NULL
                        OR (location.plaza_id IS NULL
                            AND EXISTS (SELECT 1 FROM dbo.plazas place
                                         WHERE place.centro_id = @CenterId AND place.unidad_id = location.unidad_id AND place.estado = 'ACTIVE'))))
        """;

    /// <summary>Sin contacto urgente y sin motivo (CJ, tercera 4.4). Tiene contacto si alguna designación AGREGAR o REEMPLAZAR de un familiar no
    /// la anula otra posterior (REEMPLAZAR, SIN_CONTACTO o QUITAR de ese familiar): la misma regla que EmergencyContactSet.Current. Tiene motivo si
    /// la última es SIN_CONTACTO. Alias scoped.</summary>
    internal const string WithoutEmergencyContact = """
        NOT EXISTS (SELECT 1 FROM dbo.residentes_contacto_urgente contact
                     WHERE contact.residente_id = scoped.ResidentId AND contact.centro_id = @CenterId
                       AND contact.accion_codigo IN ('AGREGAR', 'REEMPLAZAR') AND contact.vinculo_id IS NOT NULL
                       AND NOT EXISTS (SELECT 1 FROM dbo.residentes_contacto_urgente later
                                        WHERE later.residente_id = contact.residente_id AND later.centro_id = contact.centro_id
                                          AND later.numero > contact.numero
                                          AND (later.accion_codigo IN ('REEMPLAZAR', 'SIN_CONTACTO')
                                               OR (later.accion_codigo = 'QUITAR' AND later.vinculo_id = contact.vinculo_id))))
        AND ISNULL((SELECT TOP (1) last_designation.accion_codigo FROM dbo.residentes_contacto_urgente last_designation
                     WHERE last_designation.residente_id = scoped.ResidentId AND last_designation.centro_id = @CenterId
                     ORDER BY last_designation.numero DESC), '') <> 'SIN_CONTACTO'
        """;

    /// <summary>Foto de más de 12 meses (CJ, foto 2.3; ResidentPhotoRenewal), con la hora de la base de datos. Alias scoped.</summary>
    internal const string PhotoToRenew = """
        EXISTS (SELECT 1 FROM dbo.fotos_residente photo
                 WHERE photo.residente_id = scoped.ResidentId AND photo.centro_id = @CenterId
                   AND photo.actualizada_en <= DATEADD(MONTH, -12, SYSUTCDATETIME()))
        """;

    /// <summary>Un aviso de baja vivo (script 0139) y ya sin episodios abiertos: Administración puede dar la baja. Alias scoped.</summary>
    internal const string DischargeReady = """
        EXISTS (SELECT 1 FROM dbo.avisos_baja notice
                 WHERE notice.residente_id = scoped.ResidentId AND notice.centro_id = @CenterId
                   AND notice.retirado_en IS NULL AND notice.terminado_por_baja_id IS NULL)
        AND NOT EXISTS (SELECT 1 FROM dbo.eventos_asistenciales open_event WITH (FORCESEEK)
                         WHERE open_event.residente_id = scoped.ResidentId AND open_event.centro_id = @CenterId AND open_event.estado_codigo <> 'CERRADO')
        """;

    /// <summary>Un aviso de baja vivo que ya ha caducado (DischargeNotice.ExpiryDays) con episodios todavía abiertos: hay que volver a avisar o retirarlo. Alias scoped.</summary>
    internal static readonly string DischargeNoticeExpired = $"""
        EXISTS (SELECT 1 FROM dbo.avisos_baja notice
                 WHERE notice.residente_id = scoped.ResidentId AND notice.centro_id = @CenterId
                   AND notice.retirado_en IS NULL AND notice.terminado_por_baja_id IS NULL
                   AND notice.avisado_en <= DATEADD(DAY, -{DischargeNotice.ExpiryDays}, SYSUTCDATETIME()))
        AND EXISTS (SELECT 1 FROM dbo.eventos_asistenciales open_event WITH (FORCESEEK)
                     WHERE open_event.residente_id = scoped.ResidentId AND open_event.centro_id = @CenterId AND open_event.estado_codigo <> 'CERRADO')
        """;

    /// <summary>Suspendido por un ingreso hospitalario desde hace 30 días o más, con la hora de la base de datos: su familia ya no lee el portal. Alias scoped.</summary>
    internal static readonly string LongSuspension = $"""
        EXISTS (SELECT 1 FROM dbo.suspensiones_residente suspension
                 WHERE suspension.residente_id = scoped.ResidentId AND suspension.centro_id = @CenterId AND suspension.finalizada_en IS NULL
                   AND suspension.iniciada_en <= DATEADD(DAY, -{FamilyPortalVisibility.SuspensionReadDays}, SYSUTCDATETIME()))
        """;

    public async Task<AdministrationOverview> ReadAsync(
        AccountAdministrationAccess access, AdministrationOverviewPeriod period, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlProfessionalAccountRepository.EnsureAdministratorAsync(connection, null, access, ct);
        var today = period.Today.ToDateTime(TimeOnly.MinValue);
        return await connection.QuerySingleAsync<AdministrationOverview>(new CommandDefinition($"""
            {ScopedAuthorizationsTables}

            SELECT
                (SELECT COUNT(*) FROM @scoped scoped WHERE {WithoutEmergencyContact}) AS ResidentsWithoutEmergencyContact,
                (SELECT COUNT(*) FROM @scoped scoped WHERE {LocationPending}) AS ResidentsLocationPending,
                (SELECT COUNT(*) FROM @latest WHERE StatusCode IS NULL OR StatusCode = 'PENDIENTE') AS AuthorizationsPending,
                (SELECT COUNT(*) FROM @latest WHERE StatusCode = 'ACTIVA' AND ValidUntil >= @Today AND ValidUntil <= @SoonLimit) AS AuthorizationsExpiringSoon,
                (SELECT COUNT(*) FROM @latest WHERE StatusCode = 'ACTIVA' AND ValidUntil < @Today) AS AuthorizationsExpired,
                (SELECT COUNT(*) FROM dbo.citas_solicitudes WHERE centro_id = @CenterId AND estado_codigo = 'PENDIENTE') AS AppointmentRequestsPending,
                (SELECT COUNT(*) FROM dbo.citas_solicitudes WHERE centro_id = @CenterId AND estado_codigo = 'PROPUESTA'
                    AND propuesta_caduca_en > @Now) AS AppointmentRequestsAwaitingFamily,
                (SELECT COUNT(*) FROM dbo.citas WHERE centro_id = @CenterId AND estado_codigo = 'CONFIRMADA'
                    AND inicio_en >= @TodayStart AND inicio_en < @TomorrowStart) AS AppointmentsToday,
                (SELECT COUNT(*) FROM dbo.citas WHERE centro_id = @CenterId AND estado_codigo = 'CONFIRMADA'
                    AND inicio_en >= @TomorrowStart AND inicio_en < @ComingEnd) AS AppointmentsComing,
                (SELECT COUNT(*) FROM dbo.citas WHERE centro_id = @CenterId AND estado_codigo = 'CONFIRMADA'
                    AND inicio_en <= @Now) AS AppointmentsPastUnclosed,
                (SELECT COUNT(*) FROM @scoped scoped WHERE {PhotoToRenew}) AS PhotosToRenew,
                (SELECT COUNT(*) FROM @scoped scoped WHERE {DischargeReady}) AS DischargesReady,
                (SELECT COUNT(*) FROM @scoped scoped WHERE {DischargeNoticeExpired}) AS DischargeNoticesExpired,
                (SELECT COUNT(*) FROM @scoped scoped WHERE {LongSuspension}) AS LongSuspensions
            """,
            new
            {
                access.ProfileScopeId, CenterId = access.CenterId.Value, Today = today,
                SoonLimit = today.AddDays(AdministrationOverviewRules.ExpiringSoonDays), Now = period.Now.UtcDateTime,
                TodayStart = period.TodayStart.UtcDateTime, TomorrowStart = period.TomorrowStart.UtcDateTime, ComingEnd = period.ComingEnd.UtcDateTime,
            }, cancellationToken: ct));
    }
}
