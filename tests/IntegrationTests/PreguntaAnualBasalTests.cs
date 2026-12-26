using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Baseline.Catalogs;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>Pregunta anual del basal, «¿Sigue igual?» (CJ, 2026-12-19, 1.1 y 1.2, y 2026-12-26, 2.1 a 2.3; script 0145; lectura de dpo-residapp, 2026-12-20): a los
/// 12 meses le sale a Enfermería con el permiso de reevaluar, nunca suspendido ni con un borrador abierto, y cada respuesta es una fila que no se cambia ni se
/// borra. El basal se firma hoy y es el reloj el que se adelanta. Cada prueba crea su centro.</summary>
public class PreguntaAnualBasalTests
{
    private static readonly string[] BaselinePermissions = ["BASELINE_INITIAL_COMPLETE", "BASELINE_REEVALUATE"];

    private readonly SqlBaselineRepository _baselines = new(TestDatabase.ConnectionFactory);

    private sealed record Setup(SeededProfile Admin, SeededProfile Nurse, ResidentId Resident, DateTimeOffset SignedAt)
    {
        /// <summary>El segundo entero siguiente a cumplirse el año: con milisegundos, SQL Server redondea y las horas no se podrían comparar.</summary>
        public DateTimeOffset Year => new DateTimeOffset(SignedAt.Year, SignedAt.Month, SignedAt.Day, SignedAt.Hour, SignedAt.Minute, SignedAt.Second, TimeSpan.Zero).AddMonths(12).AddSeconds(1);
    }

    private async Task<Setup> SeedAsync()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId, BaselinePermissions);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Pregunta Anual");
        await SignAsync(nurse, resident, BaselineReason.Alta);
        return new Setup(admin, nurse, resident, await SignedAtAsync(resident, 1));
    }

    private Task<CreateBaselineDraftResult> CreateDraftAsync(SeededProfile nurse, ResidentId resident, BaselineReason reason) =>
        _baselines.CreateDraftAsync(new CreateBaselineDraftInput(
            nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, resident, reason,
            InformationSourceCode.ValoracionDirecta, null, new DateOnly(2026, 9, 14), Guid.NewGuid()));

    private async Task SignAsync(SeededProfile nurse, ResidentId resident, BaselineReason reason)
    {
        var created = await CreateDraftAsync(nurse, resident, reason);
        var owner = new OwnedActiveDraftInput(nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, resident);
        if (reason == BaselineReason.Alta)
        {
            foreach (var (area, answer) in BaselineTestData.NineAreas())
            {
                await _baselines.SaveAreaAsync(new SaveBaselineDraftAreaInput(owner, area, answer, null));
            }
            await _baselines.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(owner, new DateOnly(2026, 9, 14), BaselineTestData.FullBarthelItems()));
        }
        await _baselines.SignDraftAsync(new SignBaselineDraftInput(
            nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, resident, created.DraftId,
            (await _baselines.LoadOwnedDraftAsync(owner))!.DraftRevision, Guid.NewGuid()));
    }

    private ReviewBaselineYearly Build(SeededProfile who)
    {
        var session = new FixedReviewSessionIdentityProvider(who.ExternalSubject);
        return new ReviewBaselineYearly(
            new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), session, _baselines);
    }

    private Task<ApplicationResult<IReadOnlyList<BaselineReviewDue>>> ListAsync(SeededProfile who, DateTimeOffset now) =>
        Build(who).ListAsync(who.ProfileScopeId, who.CenterId, now);

    private Task<ApplicationResult<bool>> ConfirmAsync(SeededProfile who, ResidentId resident, DateTimeOffset now, int version = 1) =>
        Build(who).ConfirmAsync(who.ProfileScopeId, who.CenterId, resident, version, now);

    private static async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters) ?? throw new InvalidOperationException("Sin resultado.");
    }

    private static async Task ExecuteAsync(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private static async Task<DateTimeOffset> SignedAtAsync(ResidentId resident, int version) => new(await ScalarAsync<DateTime>(
        "SELECT firmado_en FROM dbo.basales_version WHERE residente_id = @id AND numero_version = @version", new { id = resident.Value, version }), TimeSpan.Zero);

    private static Task<int> ConfirmationsAsync(ResidentId resident) =>
        ScalarAsync<int>("SELECT COUNT(*) FROM dbo.basales_confirmaciones WHERE residente_id = @id", new { id = resident.Value });

    private static Task<int> AuditedAsync(ResidentId resident) => ScalarAsync<int>(
        "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @id AND accion_codigo = 'BASELINE_CONFIRM'", new { id = resident.Value });

    private static async Task AssertNothingSavedAsync(ResidentId resident)
    {
        Assert.Equal(0, await ConfirmationsAsync(resident));
        Assert.Equal(0, await AuditedAsync(resident));
    }

    [Fact]
    public async Task Al_anio_se_pregunta_y_al_contestar_queda_quien_cuando_y_su_auditoria_y_no_vuelve_hasta_un_anio_despues()
    {
        var s = await SeedAsync();

        Assert.Empty((await ListAsync(s.Nurse, s.SignedAt.AddMonths(12).AddSeconds(-1))).Value!);
        var early = await ConfirmAsync(s.Nurse, s.Resident, s.SignedAt.AddMonths(12).AddSeconds(-1));
        Assert.Equal((ApplicationFailureCode.Conflict, ApplicationResultRunner.BaselineConfirmationNotApplicableMessage), (early.Error!.Code, early.Error.Message));
        await AssertNothingSavedAsync(s.Resident);

        var due = Assert.Single((await ListAsync(s.Nurse, s.Year)).Value!);
        Assert.Equal((s.Resident, "Residente Pregunta Anual", 1, s.SignedAt, null), (due.ResidentId, due.ResidentDisplayName, due.VersionNumber, due.SignedAt, due.LastConfirmedAt));

        var at = s.Year.AddDays(5);
        var confirmed = await ConfirmAsync(s.Nurse, s.Resident, at);

        Assert.True(confirmed.Ok, confirmed.Error?.Message);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal((s.Nurse.AccountId.Value, "ENFERMERIA", s.Nurse.CenterId.Value, at.UtcDateTime), await connection.QuerySingleAsync<(Guid, string, Guid, DateTime)>(
            "SELECT confirmado_por_cuenta_id, confirmado_por_perfil, centro_id, confirmado_en FROM dbo.basales_confirmaciones WHERE residente_id = @id", new { id = s.Resident.Value }));
        // La auditoría, a la misma hora y sobre la versión confirmada, sin ningún texto.
        Assert.Equal((s.Nurse.AccountId.Value, "ENFERMERIA", s.Nurse.UnitId.Value, "BASELINE_VERSION", at.UtcDateTime, null, true),
            await connection.QuerySingleAsync<(Guid, string, Guid, string, DateTime, string?, bool)>("""
                SELECT a.cuenta_id, a.perfil_activo, a.unidad_id, a.tipo_recurso, a.ocurrido_en, a.justificacion, CAST(IIF(c.id IS NULL, 0, 1) AS BIT)
                  FROM dbo.eventos_auditoria a WITH (NOLOCK) LEFT JOIN dbo.basales_confirmaciones c ON c.version_basal_id = a.recurso_id
                 WHERE a.residente_id = @id AND a.accion_codigo = 'BASELINE_CONFIRM'
                """, new { id = s.Resident.Value }));

        // Pulsar otra vez no deja otra fila; el año se cuenta desde la respuesta.
        Assert.Equal(ApplicationFailureCode.Conflict, (await ConfirmAsync(s.Nurse, s.Resident, at)).Error!.Code);
        Assert.Empty((await ListAsync(s.Nurse, at.AddMonths(12).AddSeconds(-1))).Value!);
        Assert.Equal(at, Assert.Single((await ListAsync(s.Nurse, at.AddMonths(12))).Value!).LastConfirmedAt);
        Assert.True((await ConfirmAsync(s.Nurse, s.Resident, at.AddMonths(13))).Ok);
        Assert.Equal(2, await ConfirmationsAsync(s.Resident));

        // El historial del basal enseña cada fecha, la más reciente primero; el contenido de la versión y la línea temporal no la llevan.
        var input = new ReadCurrentBaselineSummaryInput(s.Nurse.CenterId, s.Resident);
        Assert.Equal([at.AddMonths(13), at], Assert.Single(await _baselines.ReadHistoryAsync(input)).Confirmations!);
        Assert.Null((await _baselines.ReadVersionAsync(input, 1))!.Header.Confirmations);
        var timeline = await new SqlChangeInboxDirectory(TestDatabase.ConnectionFactory).ListTimelineAsync(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.Resident);
        Assert.DoesNotContain(timeline, entry => entry.At >= at);
    }

    [Fact]
    public async Task Un_basal_nuevo_empieza_de_cero_y_no_se_confirma_el_que_ya_no_es_el_vigente()
    {
        var s = await SeedAsync();
        Assert.True((await ConfirmAsync(s.Nurse, s.Resident, s.Year)).Ok);
        await SignAsync(s.Nurse, s.Resident, BaselineReason.RevisionProgramada);
        var secondYear = (await SignedAtAsync(s.Resident, 2)).AddMonths(12);

        // Cuenta desde la firma de la segunda, no desde la confirmación de la primera, que es posterior.
        var due = Assert.Single((await ListAsync(s.Nurse, secondYear)).Value!);
        Assert.Equal((2, null), (due.VersionNumber, due.LastConfirmedAt));
        // Contestar con la primera todavía en pantalla no confirma ninguna.
        Assert.Equal(ApplicationFailureCode.Conflict, (await ConfirmAsync(s.Nurse, s.Resident, secondYear.AddYears(3), version: 1)).Error!.Code);
        Assert.Equal(1, await ConfirmationsAsync(s.Resident));
        var history = await _baselines.ReadHistoryAsync(new ReadCurrentBaselineSummaryInput(s.Nurse.CenterId, s.Resident));
        Assert.Equal([(2, 0), (1, 1)], history.Select(v => (v.VersionNumber, v.Confirmations!.Count)));
    }

    [Fact]
    public async Task Solo_contesta_Enfermeria_con_el_permiso_de_reevaluar_y_el_residente_en_su_ambito()
    {
        var s = await SeedAsync();
        var withoutPermission = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, s.Nurse.CenterId, s.Nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, s.Nurse.CenterId, s.Nurse.UnitId, BaselinePermissions);
        var otherCenter = await SeedFixture.CreateProfileAsync(SystemProfile.Enfermeria, BaselinePermissions);
        var otherUnitId = Guid.NewGuid();
        await ExecuteAsync("""
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@otherUnitId, @center, @code, @code, 'ACTIVE', SYSUTCDATETIME(), N'RESIDENCIA')
            """, new { otherUnitId, center = s.Nurse.CenterId.Value, code = $"OTRA-{otherUnitId.ToString("N")[..8]}" });
        var otherUnit = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, s.Nurse.CenterId, UnitId.From(otherUnitId), BaselinePermissions);

        // A quien no puede contestar no se le pregunta.
        foreach (var nurse in new[] { withoutPermission, otherCenter, otherUnit })
        {
            Assert.Empty((await ListAsync(nurse, s.Year)).Value!);
        }
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await ListAsync(doctor, s.Year)).Error!.Code);
        foreach (var who in new[] { withoutPermission, doctor, otherCenter, otherUnit })
        {
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await ConfirmAsync(who, s.Resident, s.Year)).Error!.Code);
        }

        // Y tampoco si le quitan el permiso después.
        Assert.Single((await ListAsync(s.Nurse, s.Year)).Value!);
        await ExecuteAsync("UPDATE dbo.permisos_perfil SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = concedido_por_cuenta_id WHERE ambito_perfil_id = @id",
            new { id = s.Nurse.ProfileScopeId });
        Assert.Empty((await ListAsync(s.Nurse, s.Year)).Value!);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await ConfirmAsync(s.Nurse, s.Resident, s.Year)).Error!.Code);
        await AssertNothingSavedAsync(s.Resident);
    }

    [Fact]
    public async Task Suspendido_no_se_pregunta_ni_se_contesta_y_al_volver_se_espera_dos_meses()
    {
        var s = await SeedAsync();
        var suspensionId = Guid.NewGuid();
        await ExecuteAsync("""
            INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en)
            VALUES (@suspensionId, @resident, @center, @unit, @by, @startedAt)
            """, new
        {
            suspensionId, resident = s.Resident.Value, center = s.Nurse.CenterId.Value, unit = s.Nurse.UnitId.Value, by = s.Admin.AccountId.Value,
            startedAt = s.SignedAt.AddMonths(11).UtcDateTime,
        });

        Assert.Empty((await ListAsync(s.Nurse, s.Year)).Value!);
        var suspended = await ConfirmAsync(s.Nurse, s.Resident, s.Year);
        Assert.Equal(ApplicationResultRunner.ResidentSuspendedMessage, suspended.Error!.Message);

        // El año se cumplió con el residente en el hospital: vuelve a los 14 meses y se pregunta a los 16.
        var returned = s.Year.AddMonths(2);
        await ExecuteAsync("UPDATE dbo.suspensiones_residente SET finalizada_en = @at, finalizada_por_cuenta_id = @by WHERE id = @suspensionId",
            new { suspensionId, at = returned.UtcDateTime, by = s.Admin.AccountId.Value });
        Assert.Empty((await ListAsync(s.Nurse, returned.AddMonths(2).AddSeconds(-1))).Value!);
        Assert.Equal(ApplicationResultRunner.BaselineConfirmationNotApplicableMessage,
            (await ConfirmAsync(s.Nurse, s.Resident, returned.AddMonths(2).AddSeconds(-1))).Error!.Message);
        await AssertNothingSavedAsync(s.Resident);

        Assert.Single((await ListAsync(s.Nurse, returned.AddMonths(2))).Value!);
        Assert.True((await ConfirmAsync(s.Nurse, s.Resident, returned.AddMonths(2))).Ok);
    }

    [Fact]
    public async Task Con_un_borrador_de_basal_abierto_no_se_pregunta_ni_se_contesta_y_al_cancelarlo_vuelve()
    {
        var s = await SeedAsync();
        await CreateDraftAsync(s.Nurse, s.Resident, BaselineReason.RevisionProgramada);

        Assert.Empty((await ListAsync(s.Nurse, s.Year)).Value!);
        Assert.Equal(ApplicationResultRunner.BaselineConfirmationNotApplicableMessage, (await ConfirmAsync(s.Nurse, s.Resident, s.Year)).Error!.Message);
        await AssertNothingSavedAsync(s.Resident);

        await _baselines.CancelDraftAsync(new CancelBaselineDraftInput(
            new OwnedActiveDraftInput(s.Nurse.AccountId, SystemProfile.Enfermeria, s.Nurse.CenterId, s.Resident), "Sigue igual"));
        Assert.Single((await ListAsync(s.Nurse, s.Year)).Value!);
        Assert.True((await ConfirmAsync(s.Nurse, s.Resident, s.Year)).Ok);
    }

    [Fact]
    public async Task De_baja_no_se_pregunta_ni_se_contesta()
    {
        var s = await SeedAsync();
        Assert.True((await EstadoResidenteTests.Build(s.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, "Vuelve con su familia."))).Ok);

        Assert.Empty((await ListAsync(s.Nurse, s.Year)).Value!);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await ConfirmAsync(s.Nurse, s.Resident, s.Year)).Error!.Code);
        await AssertNothingSavedAsync(s.Resident);
    }

    /// <summary>La baja de quien está ingresado termina la suspensión, pero no es la vuelta del hospital: se espera 2 meses desde que se reactiva. Con varios
    /// ingresos cuenta la última vuelta, y una baja sin ingreso no cambia nada: el año sigue contando desde la firma.</summary>
    [Fact]
    public async Task Tras_una_baja_estando_ingresado_se_espera_dos_meses_desde_que_se_reactiva()
    {
        var s = await SeedAsync();
        var (discharged, reactivated) = (s.Year, s.Year.AddMonths(3));
        Task StayAsync(DateTimeOffset from, DateTimeOffset to) => ExecuteAsync("""
            INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en, finalizada_en, finalizada_por_cuenta_id)
            VALUES (NEWID(), @resident, @center, @unit, @by, @from, @to, @by)
            """, new
        {
            resident = s.Resident.Value, center = s.Nurse.CenterId.Value, unit = s.Nurse.UnitId.Value, by = s.Admin.AccountId.Value, from = from.UtcDateTime, to = to.UtcDateTime,
        });
        Task DischargedAsync(DateTimeOffset at, DateTimeOffset until) => ExecuteAsync("""
            INSERT INTO dbo.bajas_residente (id, residente_id, centro_id, episodio_id, unidad_id, motivo_codigo, conservar_hasta, dada_por_cuenta_id, dada_en, reactivada_en, reactivada_por_cuenta_id)
            SELECT NEWID(), residente_id, centro_id, id, @unit, 'ALTA_VOLUNTARIA', '2050-01-01', @by, @at, @until, @by FROM dbo.episodios_residente_centro WHERE residente_id = @resident
            """, new { resident = s.Resident.Value, unit = s.Nurse.UnitId.Value, by = s.Admin.AccountId.Value, at = at.UtcDateTime, until = until.UtcDateTime });

        // Una baja sin ingreso, ya reactivada: al año se pregunta igual.
        await DischargedAsync(s.Year.AddMonths(-2), s.Year.AddMonths(-1));
        Assert.Single((await ListAsync(s.Nurse, s.Year)).Value!);

        // Dos ingresos: del primero volvió; en el segundo se le dio de baja, y volvió 3 meses después.
        await StayAsync(s.Year.AddMonths(-6), s.Year.AddMonths(-5));
        Assert.Single((await ListAsync(s.Nurse, s.Year)).Value!);
        await StayAsync(s.Year.AddMonths(-1), discharged);
        await DischargedAsync(discharged, reactivated);

        Assert.Empty((await ListAsync(s.Nurse, reactivated.AddMonths(2).AddSeconds(-1))).Value!);
        Assert.Equal(ApplicationFailureCode.Conflict, (await ConfirmAsync(s.Nurse, s.Resident, reactivated.AddMonths(2).AddSeconds(-1))).Error!.Code);
        await AssertNothingSavedAsync(s.Resident);
        Assert.Single((await ListAsync(s.Nurse, reactivated.AddMonths(2))).Value!);
        Assert.True((await ConfirmAsync(s.Nurse, s.Resident, reactivated.AddMonths(2))).Ok);
    }

    /// <summary>Lo anterior se apoya en que la aplicación termina la suspensión y guarda la baja a la misma hora.</summary>
    [Fact]
    public async Task La_baja_de_un_residente_ingresado_y_el_fin_de_su_suspension_llevan_la_misma_hora()
    {
        var s = await SeedAsync();
        var status = EstadoResidenteTests.Build(s.Admin.ExternalSubject);
        Assert.True((await status.SuspendAsync(new SuspendResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid(), "Hospital de referencia."))).Ok);
        Assert.True((await status.DischargeAsync(new DischargeResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, "Se queda en otro centro."))).Ok);
        Assert.True((await status.ReactivateAsync(new ReactivateResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid(), s.Admin.UnitId, null, null))).Ok);

        Assert.Equal(1, await ScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.suspensiones_residente s JOIN dbo.bajas_residente b ON b.residente_id = s.residente_id AND b.dada_en = s.finalizada_en
             WHERE s.residente_id = @id AND b.reactivada_en IS NOT NULL
            """, new { id = s.Resident.Value }));
        // Reactivado, el basal de antes sigue vigente y se vuelve a preguntar.
        Assert.Single((await ListAsync(s.Nurse, s.Year)).Value!);
    }

    /// <summary>Un ámbito limitado a ciertos residentes ni ve ni confirma a los demás; al añadirlo, sí; y al quitárselo, tampoco.</summary>
    [Fact]
    public async Task Con_el_ambito_limitado_a_ciertos_residentes_solo_se_pregunta_por_ellos()
    {
        var s = await SeedAsync();
        var other = await AdministracionResidentesTests.CreateResidentAsync(s.Admin, "Residente Pregunta Anual Otro");
        Task LimitToAsync(ResidentId resident) => ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_residente (id, ambito_perfil_id, centro_id, residente_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @center, @resident, SYSUTCDATETIME(), @by)
            """, new { scope = s.Nurse.ProfileScopeId, center = s.Nurse.CenterId.Value, resident = resident.Value, by = s.Admin.AccountId.Value });
        async Task AssertNotAskedAsync()
        {
            Assert.Empty((await ListAsync(s.Nurse, s.Year)).Value!);
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await ConfirmAsync(s.Nurse, s.Resident, s.Year)).Error!.Code);
            await AssertNothingSavedAsync(s.Resident);
        }

        await LimitToAsync(other);
        await AssertNotAskedAsync();
        await LimitToAsync(s.Resident);
        Assert.Equal(s.Resident, Assert.Single((await ListAsync(s.Nurse, s.Year)).Value!).ResidentId);
        await ExecuteAsync("UPDATE dbo.ambitos_perfil_residente SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @by WHERE residente_id = @resident",
            new { by = s.Admin.AccountId.Value, resident = s.Resident.Value });
        await AssertNotAskedAsync();
    }

    [Fact]
    public async Task Tras_un_traslado_se_pregunta_en_la_unidad_nueva_y_ya_no_en_la_de_antes()
    {
        var s = await SeedAsync();
        var destination = UnitId.From(Guid.NewGuid());
        await ExecuteAsync("""
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@unit, @center, @code, N'Unidad de destino', 'ACTIVE', SYSUTCDATETIME(), N'RESIDENCIA');
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @center, @unit, SYSUTCDATETIME(), @by)
            """, new
        {
            unit = destination.Value, center = s.Nurse.CenterId.Value, code = $"DEST-{destination.Value.ToString("N")[..8]}", scope = s.Admin.ProfileScopeId, by = s.Admin.AccountId.Value,
        });
        var nurseThere = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, s.Nurse.CenterId, destination, BaselinePermissions);
        Assert.Empty((await ListAsync(nurseThere, s.Year)).Value!);
        var transfer = new ResidentTransferApplicationService(
            new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new FixedReviewSessionIdentityProvider(s.Admin.ExternalSubject),
            new SqlResidentTransferRepository(TestDatabase.ConnectionFactory));
        Assert.True((await transfer.TransferAsync(new TransferResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, s.Admin.UnitId, destination, null, null, Guid.NewGuid()))).Ok);

        Assert.Empty((await ListAsync(s.Nurse, s.Year)).Value!);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await ConfirmAsync(s.Nurse, s.Resident, s.Year)).Error!.Code);
        await AssertNothingSavedAsync(s.Resident);
        Assert.Equal("Unidad de destino", Assert.Single((await ListAsync(nurseThere, s.Year)).Value!).UnitName);
        Assert.True((await ConfirmAsync(nurseThere, s.Resident, s.Year)).Ok);
        Assert.Equal(destination.Value, await ScalarAsync<Guid>(
            "SELECT unidad_id FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @id AND accion_codigo = 'BASELINE_CONFIRM'", new { id = s.Resident.Value }));
    }

    /// <summary>Lo que impide la base aunque la aplicación se equivocara: una versión que no es la vigente, un residente de baja o con un borrador abierto, otro
    /// perfil, y cambiar o borrar lo guardado.</summary>
    [Fact]
    public async Task La_base_rechaza_lo_que_la_aplicacion_no_deberia_escribir_y_no_deja_cambiar_ni_borrar()
    {
        var s = await SeedAsync();
        Task InsertAsync(int version = 1, string profile = "ENFERMERIA") => ExecuteAsync("""
            INSERT INTO dbo.basales_confirmaciones (id, version_basal_id, residente_id, centro_id, confirmado_por_cuenta_id, confirmado_por_perfil, confirmado_en)
            SELECT NEWID(), id, residente_id, centro_id, @by, @profile, SYSUTCDATETIME() FROM dbo.basales_version WHERE residente_id = @resident AND numero_version = @version
            """, new { by = s.Nurse.AccountId.Value, profile, resident = s.Resident.Value, version });
        async Task RejectedAsync(string expected, Func<Task> write) => Assert.Contains(expected, (await Assert.ThrowsAsync<SqlException>(write)).Message);

        await InsertAsync();
        await RejectedAsync("CK_bcf_perfil", () => InsertAsync(profile: "MEDICINA"));
        await RejectedAsync("BASELINE_CONFIRMATION_IMMUTABLE",
            () => ExecuteAsync("UPDATE dbo.basales_confirmaciones SET confirmado_en = SYSUTCDATETIME() WHERE residente_id = @id", new { id = s.Resident.Value }));
        await RejectedAsync("BASELINE_CONFIRMATION_IMMUTABLE",
            () => ExecuteAsync("DELETE FROM dbo.basales_confirmaciones WHERE residente_id = @id", new { id = s.Resident.Value }));

        await CreateDraftAsync(s.Nurse, s.Resident, BaselineReason.RevisionProgramada);
        await RejectedAsync("BASELINE_CONFIRMATION_NOT_APPLICABLE", () => InsertAsync());
        await _baselines.CancelDraftAsync(new CancelBaselineDraftInput(
            new OwnedActiveDraftInput(s.Nurse.AccountId, SystemProfile.Enfermeria, s.Nurse.CenterId, s.Resident), "Prueba"));
        await SignAsync(s.Nurse, s.Resident, BaselineReason.RevisionProgramada);
        await RejectedAsync("BASELINE_CONFIRMATION_NOT_APPLICABLE", () => InsertAsync(version: 1));

        var suspension = await EstadoResidenteTests.Build(s.Admin.ExternalSubject).SuspendAsync(new SuspendResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid(), "Hospital de referencia."));
        Assert.True(suspension.Ok, suspension.Error?.Message);
        await RejectedAsync("RESIDENT_SUSPENDED", () => InsertAsync(version: 2));
        Assert.True((await EstadoResidenteTests.Build(s.Admin.ExternalSubject).ResumeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident)).Ok);
        Assert.True((await EstadoResidenteTests.Build(s.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, "Vuelve con su familia."))).Ok);
        await RejectedAsync("BASELINE_CONFIRMATION_NOT_APPLICABLE", () => InsertAsync(version: 2));
        Assert.Equal(1, await ConfirmationsAsync(s.Resident));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Dos_respuestas_a_la_vez_dejan_una_sola_fila()
    {
        var s = await SeedAsync();
        var colleague = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, s.Nurse.CenterId, s.Nurse.UnitId, BaselinePermissions);

        // Otra transacción retiene la ficha hasta que las dos respuestas están esperando.
        using var blocker = await TestDatabase.ConnectionFactory.OpenAsync();
        using var held = blocker.BeginTransaction();
        await blocker.ExecuteAsync("SELECT id FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @id", new { id = s.Resident.Value }, held);
        var answers = new[] { s.Nurse, colleague }.Select(who => Task.Run(() => ConfirmAsync(who, s.Resident, s.Year))).ToArray();
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.All(answers, answer => Assert.False(answer.IsCompleted));
        held.Commit();
        var results = await Task.WhenAll(answers);

        Assert.Single(results, r => r.Ok);
        Assert.Equal(ApplicationResultRunner.BaselineConfirmationNotApplicableMessage, results.Single(r => !r.Ok).Error!.Message);
        Assert.Equal(1, await ConfirmationsAsync(s.Resident));
        Assert.Equal(1, await AuditedAsync(s.Resident));
    }

    [Fact]
    public async Task Direccion_Clinica_ve_en_la_trazabilidad_quien_lo_confirmo_y_cuando()
    {
        var s = await SeedAsync();
        await ExecuteAsync("UPDATE dbo.cuentas SET nombre_visible = N'Marta Ficticia' WHERE id = @id", new { id = s.Nurse.AccountId.Value });
        Assert.True((await ConfirmAsync(s.Nurse, s.Resident, s.Year)).Ok);
        var direction = await SeedFixture.AddProfileToCenterAsync(SystemProfile.DireccionClinica, s.Nurse.CenterId, s.Nurse.UnitId, ["CLINICAL_DETAIL_READ"]);

        var read = await new ReadDirectionBaseline(
                new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new FixedReviewSessionIdentityProvider(direction.ExternalSubject),
                _baselines, new SqlChangeInboxDirectory(TestDatabase.ConnectionFactory))
            .ExecuteAsync(new ReadDirectionBaselineCommand(
                direction.ProfileScopeId, direction.CenterId, s.Resident, "CLINICAL_TRACEABILITY", "INCIDENCIA_RECLAMACION", Guid.NewGuid(), "Reclamación (prueba)."));

        Assert.True(read.Ok, read.Error?.Message);
        var confirmed = Assert.Single(read.Value!.Traceability!.Entries, e => e.Action == "BASELINE_CONFIRM");
        Assert.Equal(("Marta Ficticia", SystemProfile.Enfermeria, "BASELINE_VERSION", s.Year, null),
            (confirmed.ActorName, confirmed.ActorProfile, confirmed.ResourceType, confirmed.OccurredAt, confirmed.Reason));
    }
}

file sealed class FixedReviewSessionIdentityProvider(string externalSubject) : ISessionIdentityProvider
{
    public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
        Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
}
