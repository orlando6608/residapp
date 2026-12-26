using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Authorization;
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

/// <summary>
/// Contra la instancia real de SQL Server. La declaración de acceso clínico de Dirección (CJ, 2026-10-06): finalidad y
/// justificación declaradas una vez, válidas 1 hora para un residente y un ámbito, que termina al cambiar de residente, al
/// cerrar sesión o al caducar. Cada apertura sigue escribiendo su propia fila de auditoría antes de entregar el contenido.
/// </summary>
public class ClinicalAccessDeclarationTests
{
    private readonly SqlBaselineRepository _repository = new(TestDatabase.ConnectionFactory);
    private readonly SqlResidentRepository _residents = new(TestDatabase.ConnectionFactory);

    private sealed record Scenario(SeededProfile Direction, SeededProfile Admin, ResidentId Resident);

    /// <summary>Un residente con un basal firmado y una cuenta de Dirección Clínica con permiso de lectura clínica.</summary>
    private async Task<Scenario> ScenarioAsync(bool withPermission = true, string name = "Residente Declaración Acceso")
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(
            SystemProfile.Enfermeria, admin.CenterId, admin.UnitId, ["BASELINE_INITIAL_COMPLETE", "BASELINE_REEVALUATE"]);
        var resident = await _residents.CreateWithInitialLocationAsync(new CreateResidentInput(
            admin.AccountId, SystemProfile.Administracion, admin.CenterId, admin.UnitId,
            name, new DateOnly(1940, 6, 6), DocumentedSexCode.Mujer, null, null, null, null, null, Guid.NewGuid()));
        var created = await _repository.CreateDraftAsync(new CreateBaselineDraftInput(
            nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, resident.ResidentId, BaselineReason.Alta,
            InformationSourceCode.ValoracionDirecta, null, new DateOnly(2026, 9, 14), Guid.NewGuid()));
        var owner = new OwnedActiveDraftInput(nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, resident.ResidentId);
        foreach (var (area, answer) in BaselineTestData.NineAreas())
        {
            await _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(owner, area, answer, null));
        }
        await _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(owner, new DateOnly(2026, 9, 14), BaselineTestData.FullBarthelItems()));
        await _repository.SignDraftAsync(new SignBaselineDraftInput(
            nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, resident.ResidentId, created.DraftId, (await _repository.LoadOwnedDraftAsync(owner))!.DraftRevision, Guid.NewGuid()));

        var direction = await SeedFixture.AddProfileToCenterAsync(
            SystemProfile.DireccionClinica, admin.CenterId, admin.UnitId, withPermission ? [ResidentBaselinePermission.ClinicalDetailRead.ToCode()] : null);
        return new Scenario(direction, admin, resident.ResidentId);
    }

    private static ClinicalDirectionReadInput Read(
        Scenario s, Guid operationId, Guid? reuse = null, ClinicalDetailAccessPurpose purpose = ClinicalDetailAccessPurpose.ContinuidadAsistencial,
        string justification = DirectionReadTestData.Justification, ClinicalResourceType type = ClinicalResourceType.BaselineHistory, ResidentId? resident = null) =>
        DirectionReadTestData.Input(s.Direction, s.Admin.CenterId, s.Admin.UnitId, resident ?? s.Resident, type, operationId, reuse, purpose, justification);

    private static async Task<List<(string Purpose, string? Justification)>> AuditAsync(ResidentId residentId)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return (await connection.QueryAsync<(string, string?)>(
            "SELECT proposito_codigo, justificacion FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @Id AND accion_codigo = 'CLINICAL_DETAIL_READ' ORDER BY ocurrido_en",
            new { Id = residentId.Value })).ToList();
    }

    private static async Task<int> DeclarationCountAsync(AccountId accountId, bool onlyOpen)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.QuerySingleAsync<int>($"""
            SELECT COUNT(*) FROM dbo.declaraciones_acceso_clinico WITH (NOLOCK)
             WHERE cuenta_id = @Id {(onlyOpen ? "AND terminada_en IS NULL AND caduca_en > SYSUTCDATETIME()" : "")}
            """, new { Id = accountId.Value });
    }

    [Fact]
    public async Task PrimeraLectura_CreaLaDeclaracionDeUnaHora_YAudita_ConFinalidadYJustificacion()
    {
        var s = await ScenarioAsync();
        var operationId = Guid.NewGuid();

        var headers = await _repository.ReadAsClinicalDirectionAsync(Read(s, operationId, purpose: ClinicalDetailAccessPurpose.IncidenciaReclamacion));

        Assert.Single(headers);
        var audit = Assert.Single(await AuditAsync(s.Resident));
        Assert.Equal(("INCIDENCIA_RECLAMACION", DirectionReadTestData.Justification), audit);
        var declaration = await _repository.FindActiveAccessDeclarationAsync(s.Direction.ExternalSubject, operationId, s.Direction.ProfileScopeId, s.Resident);
        Assert.NotNull(declaration);
        Assert.Equal(ClinicalDetailAccessPurpose.IncidenciaReclamacion, declaration!.Purpose);
        Assert.Equal(DirectionReadTestData.Justification, declaration.Justification);
        Assert.InRange(declaration.ExpiresAt - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(59), TimeSpan.FromMinutes(61));
    }

    [Fact]
    public async Task ConLaDeclaracionVigente_CadaAperturaDejaSuPropiaAuditoria_ConLaFinalidadDeclarada()
    {
        var s = await ScenarioAsync();
        var declarationId = Guid.NewGuid();
        await _repository.ReadAsClinicalDirectionAsync(Read(s, declarationId, purpose: ClinicalDetailAccessPurpose.TrazabilidadDocumental));

        // La segunda y la tercera apertura reutilizan la declaración: el texto que traigan se ignora, vale el declarado.
        await _repository.ReadAsClinicalDirectionAsync(Read(s, Guid.NewGuid(), declarationId, ClinicalDetailAccessPurpose.ContinuidadAsistencial, "Otra cosa distinta."));
        await _repository.ReadAsClinicalDirectionAsync(Read(s, Guid.NewGuid(), declarationId, type: ClinicalResourceType.BaselineCurrent));

        var audit = await AuditAsync(s.Resident);
        Assert.Equal(3, audit.Count);
        Assert.All(audit, a => Assert.Equal(("TRAZABILIDAD_DOCUMENTAL", DirectionReadTestData.Justification), a));
        Assert.Equal(1, await DeclarationCountAsync(s.Direction.AccountId, onlyOpen: false));
    }

    [Fact]
    public async Task ReintentarLaMismaOperacionConLaCookieYaEscrita_DevuelveLoMismo_SinDuplicarAuditoria()
    {
        var s = await ScenarioAsync();
        var operationId = Guid.NewGuid();
        var first = await _repository.ReadAsClinicalDirectionAsync(Read(s, operationId));

        var retry = await _repository.ReadAsClinicalDirectionAsync(Read(s, operationId, reuse: operationId));

        Assert.Equal(first.Select(h => h.Id), retry.Select(h => h.Id));
        Assert.Single(await AuditAsync(s.Resident));
    }

    /// <summary>Repetir una lectura solo vale con su declaración vigente: terminada (también al declarar para otro residente), hay que declarar de nuevo.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepetirUnaLectura_ConSuDeclaracionTerminada_NoDevuelveNada_NiAudita(bool byAnotherResident)
    {
        var s = await ScenarioAsync();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        await _repository.ReadAsClinicalDirectionAsync(Read(s, first));
        await _repository.ReadAsClinicalDirectionAsync(Read(s, second, reuse: first));
        if (byAnotherResident)
        {
            var other = await _residents.CreateWithInitialLocationAsync(new CreateResidentInput(
                s.Admin.AccountId, SystemProfile.Administracion, s.Admin.CenterId, s.Admin.UnitId,
                "Otro Residente Repetición", new DateOnly(1941, 1, 1), DocumentedSexCode.Hombre, null, null, null, null, null, Guid.NewGuid()));
            await _repository.ReadAsClinicalDirectionAsync(Read(s, Guid.NewGuid(), resident: other.ResidentId));
        }
        else
        {
            await _repository.EndAccessDeclarationsAsync(s.Direction.ExternalSubject);
        }

        // La primera, que trae finalidad y justificación, y la segunda, amparada en ella; dentro y fuera del margen de reintento.
        foreach (var input in new[] { Read(s, first), Read(s, first, reuse: first), Read(s, second, reuse: first), Read(s, first) with { RetryMinutes = 0 } })
        {
            var ex = await Assert.ThrowsAsync<DomainValidationException>(() => _repository.ReadAsClinicalDirectionAsync(input));
            Assert.Equal("CLINICAL_ACCESS_DECLARATION_INVALID", ex.Message);
        }
        Assert.Equal(2, (await AuditAsync(s.Resident)).Count);
    }

    [Fact]
    public async Task RepetirUnaLectura_ConSuDeclaracionCaducada_NoDevuelveNada_NiAudita()
    {
        var s = await ScenarioAsync();
        var (declarationId, operationId) = (Guid.NewGuid(), Guid.NewGuid());
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            // Le quedan tres segundos (la aplicación solo las crea de minutos enteros).
            await connection.ExecuteAsync("""
                INSERT INTO dbo.declaraciones_acceso_clinico
                    (id, centro_id, cuenta_id, ambito_perfil_id, residente_id, proposito_codigo, justificacion, creada_en, caduca_en)
                VALUES (@declarationId, @centerId, @accountId, @scopeId, @residentId, 'CONTINUIDAD_ASISTENCIAL', @justification,
                        DATEADD(MINUTE, -59, SYSUTCDATETIME()), DATEADD(SECOND, 3, SYSUTCDATETIME()))
                """, new
            {
                declarationId, centerId = s.Admin.CenterId.Value, accountId = s.Direction.AccountId.Value,
                scopeId = s.Direction.ProfileScopeId, residentId = s.Resident.Value, justification = DirectionReadTestData.Justification,
            });
        }
        await _repository.ReadAsClinicalDirectionAsync(Read(s, operationId, reuse: declarationId));
        await Task.Delay(TimeSpan.FromSeconds(3.5));

        await Assert.ThrowsAsync<DomainValidationException>(() => _repository.ReadAsClinicalDirectionAsync(Read(s, operationId, reuse: declarationId)));
        Assert.Single(await AuditAsync(s.Resident));
    }

    /// <summary>Pasado el margen de reintento, volver a ver lo mismo es otro acceso: deja su fila con la finalidad ya declarada, sin declarar otra vez.</summary>
    [Fact]
    public async Task RepetirUnaLectura_PasadoElMargenDeReintento_DejaOtraFila_ConLaMismaDeclaracion()
    {
        var s = await ScenarioAsync();
        var (first, second) = (Guid.NewGuid(), Guid.NewGuid());
        var headers = await _repository.ReadAsClinicalDirectionAsync(Read(s, first, purpose: ClinicalDetailAccessPurpose.IncidenciaReclamacion));
        await _repository.ReadAsClinicalDirectionAsync(Read(s, second, first, ClinicalDetailAccessPurpose.IncidenciaReclamacion));

        foreach (var input in new[]
                 {
                     Read(s, first, purpose: ClinicalDetailAccessPurpose.IncidenciaReclamacion), // sin la cookie de la declaración
                     Read(s, first, first, ClinicalDetailAccessPurpose.IncidenciaReclamacion),
                     Read(s, second, first, ClinicalDetailAccessPurpose.IncidenciaReclamacion),
                 })
        {
            Assert.Equal(headers, await _repository.ReadAsClinicalDirectionAsync(input with { RetryMinutes = 0 }));
        }

        var audit = await AuditAsync(s.Resident);
        Assert.Equal(5, audit.Count);
        Assert.All(audit, a => Assert.Equal(("INCIDENCIA_RECLAMACION", DirectionReadTestData.Justification), a));
        Assert.Equal((1, 1), (await DeclarationCountAsync(s.Direction.AccountId, onlyOpen: false), await DeclarationCountAsync(s.Direction.AccountId, onlyOpen: true)));
        // El margen que usa la aplicación (Orlando, 2026-12-26).
        Assert.Equal(2, Read(s, first).RetryMinutes);
    }

    /// <summary>La dirección de un resultado (RepeatOnly) solo repite una lectura ya hecha por esa cuenta, con sus mismos datos: nunca empieza otra (dpo-residapp, 2026-12-26).</summary>
    [Fact]
    public async Task SoloRepetir_ValeParaUnaLecturaHecha_YNuncaEmpiezaOtra()
    {
        var s = await ScenarioAsync();
        var (declarationId, week) = (Guid.NewGuid(), Guid.NewGuid());
        var first = Read(s, declarationId, type: ClinicalResourceType.ResidentTimeline);
        var part = Read(s, week, declarationId, type: ClinicalResourceType.ResidentTimeline) with { Part = "2026-10-05" };
        await _repository.ReadAsClinicalDirectionAsync(first);
        await _repository.ReadAsClinicalDirectionAsync(part);

        await _repository.ReadAsClinicalDirectionAsync(first with { RepeatOnly = true, ReuseDeclarationId = declarationId });
        await _repository.ReadAsClinicalDirectionAsync(part with { RepeatOnly = true });
        Assert.Equal(2, (await AuditAsync(s.Resident)).Count);

        foreach (var (input, code) in new[]
                 {
                     (part with { OperationId = Guid.NewGuid() }, "CLINICAL_DETAIL_READ_NOT_FOUND"),
                     (part with { Part = "2026-09-07" }, "IDEMPOTENCY_KEY_REUSED"),
                     (part with { Part = null }, "IDEMPOTENCY_KEY_REUSED"),
                     (part with { ResourceType = ClinicalResourceType.ClosedEventsHistory }, "IDEMPOTENCY_KEY_REUSED"),
                 })
        {
            var ex = await Assert.ThrowsAsync<DomainValidationException>(() => _repository.ReadAsClinicalDirectionAsync(input with { RepeatOnly = true }));
            Assert.Equal(code, ex.Message);
        }
        Assert.Equal(2, (await AuditAsync(s.Resident)).Count);
    }

    /// <summary>El envío del formulario solo registra (SoloRegistrar) y no trae contenido; lo enseña, y cuenta los accesos, la dirección del resultado (SoloRepetir). Por eso
    /// reenviar una consulta vieja no deja una fila por el envío y otra por enseñarla.</summary>
    [Fact]
    public async Task SoloRegistrar_NoDevuelveContenido_YReenviarlaTardeNoEsOtroAcceso()
    {
        var s = await ScenarioAsync();
        var inputs = new List<ClinicalDirectionReadInput>();
        var repository = System.Reflection.DispatchProxy.Create<IBaselineRepository, RecordingRepository>();
        ((RecordingRepository)(object)repository).Setup(_repository, inputs);
        var useCase = new ReadDirectionBaseline(
            new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new FixedSession(s.Direction.ExternalSubject),
            repository, new SqlChangeInboxDirectory(TestDatabase.ConnectionFactory));
        var command = new ReadDirectionBaselineCommand(
            s.Direction.ProfileScopeId, s.Admin.CenterId, s.Resident, "BASELINE_CURRENT", "CONTINUIDAD_ASISTENCIAL", Guid.NewGuid(), "Revisión de continuidad (prueba).");

        var registered = await useCase.ExecuteAsync(command with { SoloRegistrar = true });
        Assert.True(registered.Ok, registered.Error?.Message);
        Assert.Empty(registered.Value!.Headers);
        Assert.Null(registered.Value.Content);
        var shown = await useCase.ExecuteAsync(command with { SoloRepetir = true });
        Assert.NotNull(shown.Value!.Content);
        Assert.Single(await AuditAsync(s.Resident));

        // Pasado el margen de reintento de quien enseña, el envío sigue sin dejar otra fila.
        Assert.Equal([int.MaxValue, 2], inputs.Select(i => i.RetryMinutes));
        await _repository.ReadAsClinicalDirectionAsync(inputs[0]);
        Assert.Single(await AuditAsync(s.Resident));
        await _repository.ReadAsClinicalDirectionAsync(inputs[1] with { RetryMinutes = 0 });
        Assert.Equal(2, (await AuditAsync(s.Resident)).Count);
    }

    /// <summary>Una consulta es de su declaración: otra posterior del mismo residente no la reabre, aunque repita la finalidad y la justificación.</summary>
    [Fact]
    public async Task RepetirUnaLectura_ConOtraDeclaracionIgual_NoDevuelveNada()
    {
        var s = await ScenarioAsync();
        var (first, second, later) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        await _repository.ReadAsClinicalDirectionAsync(Read(s, first));
        await _repository.ReadAsClinicalDirectionAsync(Read(s, second, reuse: first));
        await _repository.EndAccessDeclarationsAsync(s.Direction.ExternalSubject);
        await _repository.ReadAsClinicalDirectionAsync(Read(s, later));

        foreach (var operation in new[] { first, second })
        {
            var ex = await Assert.ThrowsAsync<DomainValidationException>(() => _repository.ReadAsClinicalDirectionAsync(Read(s, operation, reuse: later)));
            Assert.Equal("IDEMPOTENCY_KEY_REUSED", ex.Message);
        }
        Assert.Equal(3, (await AuditAsync(s.Resident)).Count);
    }

    private sealed class FixedSession(string externalSubject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new(externalSubject));
    }

    public class RecordingRepository : System.Reflection.DispatchProxy
    {
        private IBaselineRepository _inner = null!;
        private List<ClinicalDirectionReadInput> _inputs = null!;

        public void Setup(IBaselineRepository inner, List<ClinicalDirectionReadInput> inputs) => (_inner, _inputs) = (inner, inputs);

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args)
        {
            _inputs.AddRange(args!.OfType<ClinicalDirectionReadInput>());
            return targetMethod!.Invoke(_inner, args);
        }
    }

    [Fact]
    public async Task DosEnviosALaVez_DeLaMismaLectura_DejanUnaSolaFila()
    {
        var s = await ScenarioAsync();
        var operationId = Guid.NewGuid();

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => _repository.ReadAsClinicalDirectionAsync(Read(s, operationId)))));

        Assert.Single(await AuditAsync(s.Resident));
        Assert.Equal(1, await DeclarationCountAsync(s.Direction.AccountId, onlyOpen: false));
    }

    [Fact]
    public async Task DeclaracionDeOtroResidenteOAmbito_OInexistente_NoSirve_YNoAuditaNada()
    {
        var s = await ScenarioAsync();
        var declarationId = Guid.NewGuid();
        await _repository.ReadAsClinicalDirectionAsync(Read(s, declarationId));

        // Otro residente de la misma unidad.
        var other = await _residents.CreateWithInitialLocationAsync(new CreateResidentInput(
            s.Admin.AccountId, SystemProfile.Administracion, s.Admin.CenterId, s.Admin.UnitId,
            "Otro Residente Declaración", new DateOnly(1941, 1, 1), DocumentedSexCode.Hombre, null, null, null, null, null, Guid.NewGuid()));

        Assert.Null(await _repository.FindActiveAccessDeclarationAsync(s.Direction.ExternalSubject, declarationId, s.Direction.ProfileScopeId, other.ResidentId));
        Assert.Null(await _repository.FindActiveAccessDeclarationAsync(s.Direction.ExternalSubject, declarationId, Guid.NewGuid(), s.Resident));
        Assert.Null(await _repository.FindActiveAccessDeclarationAsync("otra-cuenta", declarationId, s.Direction.ProfileScopeId, s.Resident));
        Assert.Null(await _repository.FindActiveAccessDeclarationAsync(s.Direction.ExternalSubject, Guid.NewGuid(), s.Direction.ProfileScopeId, s.Resident));
        var ex = await Assert.ThrowsAsync<SqlException>(() =>
            _repository.ReadAsClinicalDirectionAsync(Read(s, Guid.NewGuid(), declarationId, resident: other.ResidentId)));
        Assert.Contains("CLINICAL_ACCESS_DECLARATION_INVALID", ex.Message);
        Assert.Empty(await AuditAsync(other.ResidentId));
    }

    [Fact]
    public async Task DeclaracionCaducada_NoSirve_ParaBuscarlaNiParaLeer()
    {
        var s = await ScenarioAsync();
        var declarationId = Guid.NewGuid();
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            // Una declaración que ya pasó de hora (el trigger solo permite terminar, no cambiar la caducidad; se inserta caducada).
            await connection.ExecuteAsync("""
                INSERT INTO dbo.declaraciones_acceso_clinico
                    (id, centro_id, cuenta_id, ambito_perfil_id, residente_id, proposito_codigo, justificacion, creada_en, caduca_en)
                VALUES (@declarationId, @centerId, @accountId, @scopeId, @residentId, 'CONTINUIDAD_ASISTENCIAL', 'Declaración antigua.',
                        DATEADD(MINUTE, -61, SYSUTCDATETIME()), DATEADD(MINUTE, -1, SYSUTCDATETIME()))
                """, new
            {
                declarationId, centerId = s.Admin.CenterId.Value, accountId = s.Direction.AccountId.Value,
                scopeId = s.Direction.ProfileScopeId, residentId = s.Resident.Value,
            });
        }

        Assert.Null(await _repository.FindActiveAccessDeclarationAsync(s.Direction.ExternalSubject, declarationId, s.Direction.ProfileScopeId, s.Resident));
        await Assert.ThrowsAsync<SqlException>(() => _repository.ReadAsClinicalDirectionAsync(Read(s, Guid.NewGuid(), declarationId)));
        Assert.Empty(await AuditAsync(s.Resident));
    }

    [Fact]
    public async Task DeclararOtraVez_TerminaLaAnterior_YTerminarTodasLasCierra()
    {
        var s = await ScenarioAsync();
        var first = Guid.NewGuid();
        await _repository.ReadAsClinicalDirectionAsync(Read(s, first));
        var second = Guid.NewGuid();
        await _repository.ReadAsClinicalDirectionAsync(Read(s, second));

        Assert.Null(await _repository.FindActiveAccessDeclarationAsync(s.Direction.ExternalSubject, first, s.Direction.ProfileScopeId, s.Resident));
        Assert.NotNull(await _repository.FindActiveAccessDeclarationAsync(s.Direction.ExternalSubject, second, s.Direction.ProfileScopeId, s.Resident));
        Assert.Equal(1, await DeclarationCountAsync(s.Direction.AccountId, onlyOpen: true));

        await _repository.EndAccessDeclarationsAsync(s.Direction.ExternalSubject);

        Assert.Equal(0, await DeclarationCountAsync(s.Direction.AccountId, onlyOpen: true));
        Assert.Null(await _repository.FindActiveAccessDeclarationAsync(s.Direction.ExternalSubject, second, s.Direction.ProfileScopeId, s.Resident));
        await _repository.EndAccessDeclarationsAsync(s.Direction.ExternalSubject); // sin ninguna abierta no falla
    }

    [Fact]
    public async Task SinPermiso_NoSeCreaDeclaracionNiAuditoria()
    {
        var s = await ScenarioAsync(withPermission: false);

        var ex = await Assert.ThrowsAsync<SqlException>(() => _repository.ReadAsClinicalDirectionAsync(Read(s, Guid.NewGuid())));

        Assert.Contains("CLINICAL_DETAIL_READ_NOT_AUTHORIZED", ex.Message);
        Assert.Equal(0, await DeclarationCountAsync(s.Direction.AccountId, onlyOpen: false));
        Assert.Empty(await AuditAsync(s.Resident));
    }

    [Fact]
    public async Task UnAmbitoQueNoEsElDeLaCuenta_NoLee_AunqueLaCuentaTengaPermiso()
    {
        var s = await ScenarioAsync();
        var foreign = DirectionReadTestData.Input(
            s.Direction with { ProfileScopeId = Guid.NewGuid() }, s.Admin.CenterId, s.Admin.UnitId, s.Resident,
            ClinicalResourceType.BaselineHistory, Guid.NewGuid());

        var ex = await Assert.ThrowsAsync<SqlException>(() => _repository.ReadAsClinicalDirectionAsync(foreign));

        Assert.Contains("CLINICAL_DETAIL_READ_NOT_AUTHORIZED", ex.Message);
        Assert.Empty(await AuditAsync(s.Resident));
    }

    [Fact]
    public async Task LaBaseDeDatos_NoAdmiteBorrarNiCambiarUnaDeclaracion_SoloTerminarla()
    {
        var s = await ScenarioAsync();
        var declarationId = Guid.NewGuid();
        await _repository.ReadAsClinicalDirectionAsync(Read(s, declarationId));
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();

        var delete = await Assert.ThrowsAsync<SqlException>(() =>
            connection.ExecuteAsync("DELETE FROM dbo.declaraciones_acceso_clinico WHERE id = @declarationId", new { declarationId }));
        var extend = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "UPDATE dbo.declaraciones_acceso_clinico SET caduca_en = DATEADD(HOUR, 5, caduca_en) WHERE id = @declarationId", new { declarationId }));
        var rewrite = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "UPDATE dbo.declaraciones_acceso_clinico SET justificacion = N'Otra.' WHERE id = @declarationId", new { declarationId }));
        var ended = await connection.ExecuteAsync(
            "UPDATE dbo.declaraciones_acceso_clinico SET terminada_en = SYSUTCDATETIME() WHERE id = @declarationId", new { declarationId });
        var reopen = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "UPDATE dbo.declaraciones_acceso_clinico SET terminada_en = NULL WHERE id = @declarationId", new { declarationId }));

        Assert.All(new[] { delete, extend, rewrite, reopen }, e => Assert.Contains("CLINICAL_ACCESS_DECLARATION_IMMUTABLE", e.Message));
        Assert.Equal(1, ended);
    }

    [Fact]
    public async Task LaAuditoria_DeLecturaClinicaDeDireccion_ExigeFinalidadDeLaListaYJustificacion()
    {
        var s = await ScenarioAsync();
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        const string insert = """
            INSERT INTO dbo.eventos_auditoria
                (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, proposito_codigo, justificacion, ocurrido_en)
            VALUES (NEWID(), @accountId, 'DIRECCION_CLINICA', @centerId, @unitId, @residentId, 'BASELINE_HISTORY', NEWID(),
                    'CLINICAL_DETAIL_READ', @purpose, @justification, SYSUTCDATETIME())
            """;
        object Row(string? purpose, string? justification) => new
        {
            accountId = s.Direction.AccountId.Value, centerId = s.Admin.CenterId.Value, unitId = s.Admin.UnitId.Value,
            residentId = s.Resident.Value, purpose, justification,
        };

        Task Insert(string? purpose, string? justification) => connection.ExecuteAsync(insert, Row(purpose, justification));

        await Insert("CONTINUIDAD_ASISTENCIAL", "Motivo concreto.");
        await Insert("SUPERVISION_CLINICA", null); // las filas anteriores a CJ siguen siendo válidas
        foreach (var (purpose, justification) in new (string?, string?)[]
        {
            ("CONTINUIDAD_ASISTENCIAL", null), ("CONTINUIDAD_ASISTENCIAL", "   "), ("SUPERVISION_CLINICA", "Con justificación."),
            ("CALIDAD_ASISTENCIAL", "Una finalidad que no está en la lista."), (null, "Sin finalidad."),
        })
        {
            var ex = await Assert.ThrowsAsync<SqlException>(() => Insert(purpose, justification));
            Assert.Contains("CK_audit_direction_read", ex.Message);
        }
    }
}
