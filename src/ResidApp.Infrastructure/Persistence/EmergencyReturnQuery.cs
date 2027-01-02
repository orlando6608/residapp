using System.Data;
using Dapper;
using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>Lo anotado sobre la vuelta de Urgencias de un episodio (script 0147). Lo anulado por residente equivocado sale sin texto de la base de datos: no basta con
/// que la pantalla lo esconda (dpo-residapp, 2027-01-02, apartado 5).</summary>
internal static class EmergencyReturnQuery
{
    /// <summary>Si el episodio tiene una vuelta vigente. eventId es una columna o un parámetro del código, nunca entrada del usuario.</summary>
    public static string LiveReturnExists(string eventId) => $"""
        EXISTS (SELECT 1 FROM dbo.vueltas_urgencias live_return
                 WHERE live_return.evento_id = {eventId} AND live_return.accion_codigo = 'REGISTRO'
                   AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias void_return
                                    WHERE void_return.registro_id = live_return.id AND void_return.accion_codigo = 'ANULACION'))
        """;

    /// <summary>Si la cadena a la que pertenece la fila se anuló por residente equivocado: entonces sus textos no se leen.</summary>
    public static string WrongResident(string table, string alias) =>
        $"EXISTS (SELECT 1 FROM {table} wrong WHERE wrong.registro_id = {alias}.registro_id AND wrong.motivo_codigo = 'RESIDENTE_EQUIVOCADO')";

    /// <summary>Lo mismo para un pendiente (alias de dbo.vueltas_urgencias_pendientes).</summary>
    public static string WrongResidentPending(string alias) =>
        $"EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_pendientes_resueltos wrong WHERE wrong.pendiente_id = {alias}.id AND wrong.motivo_codigo = 'RESIDENTE_EQUIVOCADO')";

    /// <summary>Lo anotado en cada episodio; los que no tienen nada no salen. Quien llama ya ha comprobado que el ámbito los ve.</summary>
    public static async Task<IReadOnlyDictionary<Guid, EmergencyReturnDetail>> FindAsync(
        IDbConnection connection, Guid profileScopeId, IReadOnlyCollection<Guid> eventIds, CancellationToken ct)
    {
        if (eventIds.Count == 0)
        {
            return new Dictionary<Guid, EmergencyReturnDetail>();
        }

        const string inEvents = "IN (SELECT CAST(value AS UNIQUEIDENTIFIER) FROM OPENJSON(@EventIds))";
        var parameters = new { ProfileScopeId = profileScopeId, EventIds = SqlIdList.Json(eventIds) };
        var returns = (await connection.QueryAsync<ReturnRow>(new CommandDefinition($"""
            SELECT v.evento_id AS EventId, v.registro_id AS RecordId, v.accion_codigo AS ActionCode, v.motivo_codigo AS ReasonCode, v.perfil_codigo AS ProfileCode,
                   CAST(CASE WHEN v.registrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS ByCurrentAccount, v.registrado_en AS RecordedAt,
                   c.llegada_en AS ArrivedAt, c.informe_codigo AS ReportCode, c.que_hacer AS WhatToDo, c.cambios_tratamiento AS TreatmentChanges,
                   c.controles_citas AS Checkups, c.volver_a_consultar AS WhenToConsult, c.ubicacion_informe AS ReportLocation
              FROM dbo.vueltas_urgencias v
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
              LEFT JOIN dbo.vueltas_urgencias c ON c.id = v.id AND NOT {WrongResident("dbo.vueltas_urgencias", "v")}
             WHERE v.evento_id {inEvents}
             ORDER BY v.registrado_en, v.numero
            """, parameters, cancellationToken: ct))).ToLookup(r => r.EventId);
        var assessments = (await connection.QueryAsync<AssessmentRow>(new CommandDefinition($"""
            SELECT v.evento_id AS EventId, v.registro_id AS RecordId, v.accion_codigo AS ActionCode, v.motivo_codigo AS ReasonCode, v.perfil_codigo AS ProfileCode,
                   CAST(CASE WHEN v.registrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS ByCurrentAccount, v.registrado_en AS RecordedAt,
                   c.estado_habitual AS UsualState, c.cambios AS Changes, c.vigilancia AS Watch
              FROM dbo.vueltas_urgencias_valoraciones v
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
              LEFT JOIN dbo.vueltas_urgencias_valoraciones c ON c.id = v.id AND NOT {WrongResident("dbo.vueltas_urgencias_valoraciones", "v")}
             WHERE v.evento_id {inEvents}
             ORDER BY v.registrado_en, v.numero
            """, parameters, cancellationToken: ct))).ToLookup(r => r.EventId);
        var pendings = (await connection.QueryAsync<PendingRow>(new CommandDefinition($"""
            SELECT p.evento_id AS EventId, p.id AS Id, p.perfil_codigo AS ProfileCode,
                   CAST(CASE WHEN p.registrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS ByCurrentAccount, p.registrado_en AS RecordedAt,
                   c.que_falta AS What, c.perfil_responsable_codigo AS ResponsibleCode, c.fecha_prevista AS DueDate, c.hora_prevista AS DueTime
              FROM dbo.vueltas_urgencias_pendientes p
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
              LEFT JOIN dbo.vueltas_urgencias_pendientes c ON c.id = p.id AND NOT {WrongResidentPending("p")}
             WHERE p.evento_id {inEvents}
             ORDER BY p.registrado_en, p.id
            """, parameters, cancellationToken: ct))).ToLookup(p => p.EventId);
        var closures = (await connection.QueryAsync<ClosureRow>(new CommandDefinition($"""
            SELECT r.pendiente_id AS PendingId, r.resultado_codigo AS OutcomeCode, r.motivo_codigo AS ReasonCode, r.perfil_codigo AS ProfileCode,
                   CAST(CASE WHEN r.registrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS ByCurrentAccount, r.registrado_en AS RecordedAt,
                   CASE WHEN EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_pendientes_resueltos wrong
                                      WHERE wrong.pendiente_id = r.pendiente_id AND wrong.motivo_codigo = 'RESIDENTE_EQUIVOCADO') THEN NULL ELSE r.nota END AS Note
              FROM dbo.vueltas_urgencias_pendientes_resueltos r
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE r.evento_id {inEvents}
             ORDER BY r.registrado_en, r.id
            """, parameters, cancellationToken: ct))).ToLookup(r => r.PendingId);

        return eventIds.Where(id => returns.Contains(id) || assessments.Contains(id) || pendings.Contains(id)).ToDictionary(id => id, id => new EmergencyReturnDetail(
            Chains(returns[id], r => r.ArrivedAt is { } arrivedAt
                ? new EmergencyReturn(new DateTimeOffset(arrivedAt, TimeSpan.Zero), EnumCode.ParseCode<HospitalReportStatus>(r.ReportCode!), r.WhatToDo,
                    r.TreatmentChanges, r.Checkups, r.WhenToConsult, r.ReportLocation)
                : null),
            Chains(assessments[id], r => (r.UsualState ?? r.Changes ?? r.Watch) is null ? null : new ReturnAssessment(r.UsualState, r.Changes, r.Watch)),
            [.. pendings[id].Select(p => new ReturnPendingDetail(
                p.Id,
                p.What is null ? null : new ReturnPendingItem(p.What, EnumCode.ParseCode<SystemProfile>(p.ResponsibleCode!), DateOnly.FromDateTime(p.DueDate!.Value),
                    p.DueTime is { } time ? TimeOnly.FromTimeSpan(time) : null),
                EnumCode.ParseCode<SystemProfile>(p.ProfileCode), p.ByCurrentAccount, new DateTimeOffset(p.RecordedAt, TimeSpan.Zero),
                Closure(closures[p.Id].SingleOrDefault(c => c.OutcomeCode != "ANULADO")),
                // Puede haber dos anulaciones: la segunda, siempre por residente equivocado, es la que vale.
                Closure(closures[p.Id].LastOrDefault(c => c.OutcomeCode == "ANULADO"))))]));
    }

    private static IReadOnlyList<ReturnChain<TContent>> Chains<TRow, TContent>(IEnumerable<TRow> rows, Func<TRow, TContent?> content)
        where TRow : EntryRow where TContent : class =>
        [.. rows.GroupBy(r => r.RecordId).Select(chain => new ReturnChain<TContent>(chain.Key, [.. chain.Select(r => new ReturnEntry<TContent>(
            r.ActionCode == "ANULACION", Reason(r.ReasonCode), content(r), EnumCode.ParseCode<SystemProfile>(r.ProfileCode), r.ByCurrentAccount,
            new DateTimeOffset(r.RecordedAt, TimeSpan.Zero)))]))];

    private static ReturnPendingClosure? Closure(ClosureRow? row) => row is null ? null : new ReturnPendingClosure(
        EnumCode.ParseCode<ReturnPendingOutcome>(row.OutcomeCode), Reason(row.ReasonCode), row.Note, EnumCode.ParseCode<SystemProfile>(row.ProfileCode),
        row.ByCurrentAccount, new DateTimeOffset(row.RecordedAt, TimeSpan.Zero));

    private static EmergencyReturnAmendmentReason? Reason(string? code) => code is null ? null : EnumCode.ParseCode<EmergencyReturnAmendmentReason>(code);

    private abstract class EntryRow
    {
        public Guid EventId { get; init; }
        public Guid RecordId { get; init; }
        public string ActionCode { get; init; } = "";
        public string? ReasonCode { get; init; }
        public string ProfileCode { get; init; } = "";
        public bool ByCurrentAccount { get; init; }
        public DateTime RecordedAt { get; init; }
    }

    private sealed class ReturnRow : EntryRow
    {
        public DateTime? ArrivedAt { get; init; }
        public string? ReportCode { get; init; }
        public string? WhatToDo { get; init; }
        public string? TreatmentChanges { get; init; }
        public string? Checkups { get; init; }
        public string? WhenToConsult { get; init; }
        public string? ReportLocation { get; init; }
    }

    private sealed class AssessmentRow : EntryRow
    {
        public string? UsualState { get; init; }
        public string? Changes { get; init; }
        public string? Watch { get; init; }
    }

    private sealed class PendingRow
    {
        public Guid EventId { get; init; }
        public Guid Id { get; init; }
        public string ProfileCode { get; init; } = "";
        public bool ByCurrentAccount { get; init; }
        public DateTime RecordedAt { get; init; }
        public string? What { get; init; }
        public string? ResponsibleCode { get; init; }
        public DateTime? DueDate { get; init; }
        public TimeSpan? DueTime { get; init; }
    }

    private sealed record ClosureRow(
        Guid PendingId, string OutcomeCode, string? ReasonCode, string ProfileCode, bool ByCurrentAccount, DateTime RecordedAt, string? Note);
}
