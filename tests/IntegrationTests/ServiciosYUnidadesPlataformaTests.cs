using Dapper;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Modules;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Structure;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Servicios y unidades de un centro vistos y cambiados por Plataforma (ADR 0020, B2) a través del caso de uso, con SQL real y el ámbito de Plataforma en la sesión: añadir y dar de baja un servicio con la
/// petición del centro, crear una unidad (idempotente ante un reenvío, con el código derivado del nombre) y corregir su tipo, con la lectura previa que no escribe nada. Los fallos dicen qué pasa con los textos
/// decididos por Orlando el 2026-12-09. Va en la colección <c>AvisoCambioCita</c>, como las del segundo servicio: toca la fila del centro.
/// </summary>
[Collection("AvisoCambioCita")]
public class ServiciosYUnidadesPlataformaTests
{
    private sealed class FixedTenant(TenantScope? scope) : ITenantContext
    {
        public Task<TenantScope?> GetAsync(CancellationToken ct = default) => Task.FromResult(scope);
    }

    private sealed class FixedIdentity(string subject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(subject));
    }

    private sealed record Operator(Guid ProfileScopeId, PlatformApplicationService Service);

    private static async Task<Operator> CreateOperatorAsync()
    {
        var accountId = Guid.NewGuid();
        var profileScopeId = Guid.NewGuid();
        var subject = $"test-b2-{Guid.NewGuid():N}"[..28];
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en) VALUES (@accountId, @subject, N'Operador de servicios y unidades', 'ACTIVE', SYSUTCDATETIME());
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (@profileScopeId, @accountId, @centerId, 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId)
                """, new { accountId, subject, profileScopeId, centerId = PlatformCenter.Id });
        }

        var factory = new SqlConnectionFactory(TestDatabase.ConnectionString, new FixedTenant(new TenantScope(subject, profileScopeId)));
        var service = new PlatformApplicationService(
            new SqlProfileScopeDirectoryProvider(factory), new FixedIdentity(subject), new SqlPlatformCenterDirectory(factory), new SqlPlatformCenterRepository(factory, TestDatabase.SessionPolicy),
            new SqlAccessInvitationRepository(factory), new SqlCenterModuleRepository(factory), TimeProvider.System, new SqlCenterTimeZones(factory), new SqlCenterTimeZones(factory),
            new SqlCenterServiceTypes(factory));
        return new Operator(profileScopeId, service);
    }

    private static CenterId Platform => CenterId.From(PlatformCenter.Id);

    private static PlatformCenterQuery QueryOf(Operator op, Guid centerId) => new(op.ProfileScopeId, Platform, CenterId.From(centerId));

    private static ChangeCenterServiceCommand ServiceOf(
        Operator op, Guid centerId, CenterServiceType? service, ModuleRequestChannel? channel = ModuleRequestChannel.Correo, int minutesAgo = 5) =>
        new(op.ProfileScopeId, Platform, CenterId.From(centerId), service, DateTimeOffset.UtcNow.AddMinutes(-minutesAgo), channel);

    private static CreatePlatformUnitCommand UnitOf(
        Operator op, Guid centerId, Guid operationId, string? name, CenterServiceType? service, string? code = null, ModuleRequestChannel? channel = ModuleRequestChannel.Telefono) =>
        new(op.ProfileScopeId, Platform, CenterId.From(centerId), operationId, code, name, service, DateTimeOffset.UtcNow.AddMinutes(-5), channel);

    private static async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters) ?? throw new InvalidOperationException("Sin resultado");
    }

    private static Task<int> AuditCountAsync(Guid centerId) => ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @centerId", new { centerId });

    private static string UnitName() => $"Unidad {Guid.NewGuid():N}"[..20] + " (ficticia)";

    /// <summary>Un centro de día (con una unidad y una persona en ella) al que se le ha añadido la Residencia.</summary>
    private static async Task<(Operator Op, DayCenterFixture.Day Center)> MixedCenterAsync()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var op = await CreateOperatorAsync();
        var added = await op.Service.AddCenterServiceAsync(ServiceOf(op, center.CenterId, CenterServiceType.Residencia));
        Assert.True(added.Ok, added.Error?.Message);
        return (op, center);
    }

    [Fact]
    public async Task Anadir_un_servicio_da_su_referencia_lo_deja_en_la_lista_y_en_la_constancia_y_repetirlo_se_rechaza_con_su_texto()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var op = await CreateOperatorAsync();

        var added = await op.Service.AddCenterServiceAsync(ServiceOf(op, center.CenterId, CenterServiceType.Residencia));
        var services = await op.Service.GetCenterServicesAsync(QueryOf(op, center.CenterId));
        var again = await op.Service.AddCenterServiceAsync(ServiceOf(op, center.CenterId, CenterServiceType.Residencia));

        Assert.True(added.Ok, added.Error?.Message);
        Assert.Matches("^(RESIDENCIA|CENTRO_DE_DIA)-[0-9]{4}$", added.Value!);
        Assert.Equal([CenterServiceType.Residencia, CenterServiceType.CentroDeDia], services.Value!.Services.Select(service => service.Type).Order().ToArray());
        var line = Assert.Single(services.Value.History, entry => entry.Kind == CenterServicesHistoryKind.ServiceAdded);
        Assert.Equal(CenterServiceType.Residencia, line.Service);
        Assert.Equal(added.Value, line.Reference);
        Assert.Contains(services.Value.History, entry => entry.Kind == CenterServicesHistoryKind.ServiceOrigin && entry.Service == CenterServiceType.CentroDeDia);
        Assert.False(again.Ok);
        Assert.Contains("ya ofrece ese servicio", again.Error!.Message);
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData(ModuleRequestChannel.Correo, -10)]
    [InlineData(ModuleRequestChannel.Correo, 600000)]
    public async Task Sin_una_peticion_valida_del_centro_no_se_anade_ni_se_quita_ningun_servicio(ModuleRequestChannel? channel, int minutesAgo)
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var op = await CreateOperatorAsync();
        var before = await AuditCountAsync(center.CenterId);

        var add = await op.Service.AddCenterServiceAsync(ServiceOf(op, center.CenterId, CenterServiceType.Residencia, channel, minutesAgo));
        var remove = await op.Service.RemoveCenterServiceAsync(ServiceOf(op, center.CenterId, CenterServiceType.CentroDeDia, channel, minutesAgo));

        Assert.False(add.Ok);
        Assert.Contains("La petición del centro no es válida", add.Error!.Message);
        Assert.Contains("La petición del centro no es válida", remove.Error!.Message);
        Assert.Single((await op.Service.GetCenterServicesAsync(QueryOf(op, center.CenterId))).Value!.Services);
        Assert.Equal(before, await AuditCountAsync(center.CenterId));
    }

    [Fact]
    public async Task Dar_de_baja_un_servicio_dice_por_que_no_se_puede_si_es_el_unico_o_tiene_unidades_activas_y_se_puede_sin_ellas()
    {
        var (op, center) = await MixedCenterAsync();

        var withUnits = await op.Service.RemoveCenterServiceAsync(ServiceOf(op, center.CenterId, CenterServiceType.CentroDeDia));
        var servicesNow = (await op.Service.GetCenterServicesAsync(QueryOf(op, center.CenterId))).Value!.Services;
        // La Residencia añadida no tiene unidad: se puede dar de baja; después el único que queda no.
        var removed = await op.Service.RemoveCenterServiceAsync(ServiceOf(op, center.CenterId, CenterServiceType.Residencia));
        var last = await op.Service.RemoveCenterServiceAsync(ServiceOf(op, center.CenterId, CenterServiceType.CentroDeDia));
        var absent = await op.Service.RemoveCenterServiceAsync(ServiceOf(op, center.CenterId, CenterServiceType.Residencia));

        Assert.False(withUnits.Ok);
        Assert.Contains("unidades activas de ese servicio", withUnits.Error!.Message);
        Assert.True(servicesNow.Single(service => service.Type == CenterServiceType.CentroDeDia).HasActiveUnits);
        Assert.False(servicesNow.Single(service => service.Type == CenterServiceType.Residencia).HasActiveUnits);
        Assert.True(removed.Ok, removed.Error?.Message);
        Assert.Contains("único servicio del centro", last.Error!.Message);
        Assert.Contains("no ofrece ese servicio", absent.Error!.Message);
        var history = (await op.Service.GetCenterServicesAsync(QueryOf(op, center.CenterId))).Value!.History;
        Assert.Contains(history, entry => entry.Kind == CenterServicesHistoryKind.ServiceRemoved && entry.Service == CenterServiceType.Residencia && entry.Reference == removed.Value);
    }

    [Fact]
    public async Task Crear_una_unidad_deriva_el_codigo_del_nombre_da_su_referencia_la_deja_sin_conceder_y_un_reenvio_no_crea_otra()
    {
        var (op, center) = await MixedCenterAsync();
        var unitId = Guid.NewGuid();
        var name = UnitName();

        var created = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, unitId, name, CenterServiceType.Residencia));
        var resent = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, unitId, name, CenterServiceType.Residencia));
        var other = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, unitId, name + " bis", CenterServiceType.Residencia));
        var units = (await op.Service.GetCenterUnitsAsync(QueryOf(op, center.CenterId))).Value!;

        Assert.True(created.Ok, created.Error?.Message);
        Assert.StartsWith("UNIDAD-", created.Value!);
        Assert.True(resent.Ok, resent.Error?.Message);
        Assert.Equal(created.Value, resent.Value);
        Assert.False(other.Ok);
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.unidades WHERE id = @unitId", new { unitId }));
        var unit = Assert.Single(units.Units, candidate => candidate.UnitId.Value == unitId);
        Assert.Equal(name, unit.Name);
        Assert.Equal(CenterServiceType.Residencia, unit.Type);
        Assert.True(unit.Active);
        Assert.Matches("^[A-Z0-9-]+$", unit.Code);
        Assert.Contains(units.History, entry => entry.Kind == CenterServicesHistoryKind.UnitCreated && entry.UnitName == name && entry.Reference == created.Value);
        // Nadie la tiene concedida: la Administración principal la añade (ADR 0020, punto 5).
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.ambitos_perfil_unidad WHERE unidad_id = @unitId", new { unitId }));
        // Un solo evento de creación, con «Plataforma» y la unidad en recurso_id (sin unidad_id).
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @centerId AND accion_codigo = N'UNIT_CREATE' AND perfil_activo = N'PLATAFORMA' AND recurso_id = @unitId AND unidad_id IS NULL",
            new { centerId = center.CenterId, unitId }));
    }

    [Fact]
    public async Task Dos_unidades_cuyo_nombre_da_el_mismo_codigo_reciben_un_sufijo_y_un_nombre_repetido_se_rechaza()
    {
        var (op, center) = await MixedCenterAsync();
        var first = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, Guid.NewGuid(), "Planta Dos (ficticia)", CenterServiceType.Residencia));
        var second = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, Guid.NewGuid(), "Planta-Dos (ficticia)", CenterServiceType.Residencia));
        var repeated = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, Guid.NewGuid(), "Planta Dos (ficticia)", CenterServiceType.Residencia));
        var written = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, Guid.NewGuid(), "Otra planta (ficticia)", CenterServiceType.Residencia, code: "PLANTA-DOS-FICTICIA"));

        Assert.True(first.Ok, first.Error?.Message);
        Assert.True(second.Ok, second.Error?.Message);
        var codes = (await op.Service.GetCenterUnitsAsync(QueryOf(op, center.CenterId))).Value!.Units.Select(unit => unit.Code).ToList();
        Assert.Contains("PLANTA-DOS-FICTICIA", codes);
        Assert.Contains("PLANTA-DOS-FICTICIA-2", codes);
        Assert.False(repeated.Ok);
        Assert.Equal("Ya existe una unidad con ese nombre en el centro.", repeated.Error!.Message);
        // Un código escrito que ya existe no se cambia por otro: es un conflicto.
        Assert.False(written.Ok);
        Assert.Equal("Ya existe una unidad con un código igual: cambia un poco el nombre de la unidad.", written.Error!.Message);
    }

    [Fact]
    public async Task El_nombre_mas_largo_que_se_admite_se_guarda_entero_con_un_codigo_que_cabe_y_uno_mas_largo_no()
    {
        var (op, center) = await MixedCenterAsync();
        var longest = new string('n', CenterUnit.MaxNameLength - 1);

        var first = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, Guid.NewGuid(), longest + "a", CenterServiceType.Residencia));
        // El mismo comienzo da el mismo código derivado: la segunda lleva sufijo y también tiene que caber.
        var second = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, Guid.NewGuid(), longest + "b", CenterServiceType.Residencia));
        var tooLong = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, Guid.NewGuid(), longest + "cc", CenterServiceType.Residencia));

        Assert.True(first.Ok, first.Error?.Message);
        Assert.True(second.Ok, second.Error?.Message);
        Assert.False(tooLong.Ok);
        var units = (await op.Service.GetCenterUnitsAsync(QueryOf(op, center.CenterId))).Value!.Units.Where(unit => unit.Name.StartsWith(longest, StringComparison.Ordinal)).ToList();
        Assert.Equal([longest + "a", longest + "b"], units.Select(unit => unit.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.All(units, unit => Assert.InRange(unit.Code.Length, CenterUnit.MinCodeLength, CenterUnit.MaxCodeLength));
        Assert.Equal(2, units.Select(unit => unit.Code).Distinct().Count());
    }

    [Fact]
    public async Task Dos_envios_a_la_vez_con_el_mismo_identificador_crean_una_sola_unidad_y_dan_la_misma_referencia()
    {
        var (op, center) = await MixedCenterAsync();
        var unitId = Guid.NewGuid();
        var name = UnitName();

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, unitId, name, CenterServiceType.Residencia)))));

        Assert.All(results, result => Assert.True(result.Ok, result.Error?.Message));
        Assert.Single(results.Select(result => result.Value).Distinct());
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.unidades WHERE id = @unitId", new { unitId }));
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @centerId AND accion_codigo = N'UNIT_CREATE' AND recurso_id = @unitId", new { centerId = center.CenterId, unitId }));
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.tipos_servicio_unidad WHERE unidad_id = @unitId AND numero = 1", new { unitId }));
    }

    [Fact]
    public async Task La_correccion_a_Centro_de_Dia_de_una_unidad_con_habitaciones_activas_se_ve_bloqueada_y_se_rechaza_con_su_texto()
    {
        var (op, center) = await MixedCenterAsync();
        var unitId = Guid.NewGuid();
        Assert.True((await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, unitId, UnitName(), CenterServiceType.Residencia))).Ok);
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await owner.ExecuteAsync("""
                INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                VALUES (NEWID(), @centerId, @unitId, N'Habitación 1 (ficticia)', 'ACTIVE', SYSUTCDATETIME(), @account)
                """, new { centerId = center.CenterId, unitId, account = center.AccountId });
        }

        var opened = await op.Service.GetUnitTypeCorrectionAsync(new PlatformUnitQuery(op.ProfileScopeId, Platform, CenterId.From(center.CenterId), unitId));
        var corrected = await op.Service.CorrectUnitTypeAsync(new CorrectUnitTypeCommand(op.ProfileScopeId, Platform, CenterId.From(center.CenterId), unitId, CenterServiceType.CentroDeDia));

        Assert.True(opened.Ok, opened.Error?.Message);
        Assert.Equal(UnitTypeCorrectionBlock.HasRooms, opened.Value!.Block);
        Assert.False(corrected.Ok);
        Assert.Contains("habitaciones activas", corrected.Error!.Message);
        Assert.Equal("RESIDENCIA", await ScalarAsync<string>("SELECT tipo_de_servicio FROM dbo.unidades WHERE id = @unitId", new { unitId }));
    }

    [Fact]
    public async Task Con_un_solo_servicio_no_se_crea_una_unidad_y_sin_nombre_o_sin_servicio_tampoco()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var op = await CreateOperatorAsync();
        var (mixedOp, mixed) = await MixedCenterAsync();

        var single = await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, Guid.NewGuid(), UnitName(), CenterServiceType.CentroDeDia));
        var noName = await mixedOp.Service.CreatePlatformUnitAsync(UnitOf(mixedOp, mixed.CenterId, Guid.NewGuid(), "  ", CenterServiceType.Residencia));
        var noService = await mixedOp.Service.CreatePlatformUnitAsync(UnitOf(mixedOp, mixed.CenterId, Guid.NewGuid(), UnitName(), null));
        var noId = await mixedOp.Service.CreatePlatformUnitAsync(UnitOf(mixedOp, mixed.CenterId, Guid.Empty, UnitName(), CenterServiceType.Residencia));

        Assert.Contains("ofrece un solo servicio", single.Error!.Message);
        Assert.False(noName.Ok);
        Assert.False(noService.Ok);
        Assert.False(noId.Ok);
    }

    [Fact]
    public async Task Abrir_la_correccion_de_una_unidad_dice_si_se_puede_sin_escribir_nada_y_corregirla_cambia_su_tipo_con_su_constancia()
    {
        var (op, center) = await MixedCenterAsync();
        var unitId = Guid.NewGuid();
        Assert.True((await op.Service.CreatePlatformUnitAsync(UnitOf(op, center.CenterId, unitId, UnitName(), CenterServiceType.Residencia))).Ok);
        var auditBefore = await AuditCountAsync(center.CenterId);
        var linesBefore = await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.tipos_servicio_unidad WHERE unidad_id = @unitId", new { unitId });

        var opened = await op.Service.GetUnitTypeCorrectionAsync(new PlatformUnitQuery(op.ProfileScopeId, Platform, CenterId.From(center.CenterId), unitId));

        Assert.True(opened.Ok, opened.Error?.Message);
        Assert.Equal(UnitTypeCorrectionBlock.None, opened.Value!.Block);
        Assert.Equal(CenterServiceType.CentroDeDia, opened.Value.Target);
        Assert.Equal(CenterServiceType.Residencia, opened.Value.Unit.Type);
        // Abrirla no escribe nada: ni el tipo, ni la constancia, ni la auditoría.
        Assert.Equal("RESIDENCIA", await ScalarAsync<string>("SELECT tipo_de_servicio FROM dbo.unidades WHERE id = @unitId", new { unitId }));
        Assert.Equal(linesBefore, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.tipos_servicio_unidad WHERE unidad_id = @unitId", new { unitId }));
        Assert.Equal(auditBefore, await AuditCountAsync(center.CenterId));

        var corrected = await op.Service.CorrectUnitTypeAsync(new CorrectUnitTypeCommand(op.ProfileScopeId, Platform, CenterId.From(center.CenterId), unitId, CenterServiceType.CentroDeDia));

        Assert.True(corrected.Ok, corrected.Error?.Message);
        Assert.Equal("CENTRO_DE_DIA", await ScalarAsync<string>("SELECT tipo_de_servicio FROM dbo.unidades WHERE id = @unitId", new { unitId }));
        Assert.Equal(auditBefore + 1, await AuditCountAsync(center.CenterId));
        var history = (await op.Service.GetCenterUnitsAsync(QueryOf(op, center.CenterId))).Value!.History;
        Assert.Contains(history, entry => entry.Kind == CenterServicesHistoryKind.UnitTypeCorrected && entry.Service == CenterServiceType.CentroDeDia && entry.Reference is null);
        var again = await op.Service.CorrectUnitTypeAsync(new CorrectUnitTypeCommand(op.ProfileScopeId, Platform, CenterId.From(center.CenterId), unitId, CenterServiceType.CentroDeDia));
        Assert.Contains("ya es de ese servicio", again.Error!.Message);
    }

    [Fact]
    public async Task La_correccion_de_una_unidad_que_ha_tenido_personas_se_ve_como_no_posible_y_se_rechaza_con_su_texto()
    {
        var (op, center) = await MixedCenterAsync();
        var query = new PlatformUnitQuery(op.ProfileScopeId, Platform, CenterId.From(center.CenterId), center.UnitId);

        var opened = await op.Service.GetUnitTypeCorrectionAsync(query);
        var corrected = await op.Service.CorrectUnitTypeAsync(new CorrectUnitTypeCommand(op.ProfileScopeId, Platform, CenterId.From(center.CenterId), center.UnitId, CenterServiceType.Residencia));

        Assert.True(opened.Ok, opened.Error?.Message);
        Assert.Equal(UnitTypeCorrectionBlock.HasHadPeople, opened.Value!.Block);
        Assert.False(corrected.Ok);
        Assert.Contains("ya ha tenido personas", corrected.Error!.Message);
        Assert.Equal("CENTRO_DE_DIA", await ScalarAsync<string>("SELECT tipo_de_servicio FROM dbo.unidades WHERE id = @unitId", new { unitId = center.UnitId }));
    }

    [Fact]
    public async Task La_correccion_de_una_unidad_de_otro_centro_o_inexistente_o_de_un_centro_de_un_servicio_no_se_ofrece()
    {
        var (op, center) = await MixedCenterAsync();
        var single = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);

        var unknown = await op.Service.GetUnitTypeCorrectionAsync(new PlatformUnitQuery(op.ProfileScopeId, Platform, CenterId.From(center.CenterId), Guid.NewGuid()));
        var otherCenter = await op.Service.GetUnitTypeCorrectionAsync(new PlatformUnitQuery(op.ProfileScopeId, Platform, CenterId.From(center.CenterId), single.UnitId));
        var oneService = await op.Service.GetUnitTypeCorrectionAsync(new PlatformUnitQuery(op.ProfileScopeId, Platform, CenterId.From(single.CenterId), single.UnitId));

        Assert.False(unknown.Ok);
        Assert.Contains("La unidad no existe en este centro", unknown.Error!.Message);
        Assert.False(otherCenter.Ok);
        Assert.False(oneService.Ok);
        Assert.Contains("ofrece un solo servicio", oneService.Error!.Message);
    }

    [Fact]
    public async Task Quien_no_es_Plataforma_no_lee_ni_cambia_los_servicios_y_unidades_de_un_centro()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var other = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var op = await CreateOperatorAsync();
        // Un ámbito de Plataforma que no existe: acceso denegado en todo.
        var stranger = new PlatformCenterQuery(Guid.NewGuid(), Platform, CenterId.From(center.CenterId));

        Assert.False((await op.Service.GetCenterServicesAsync(stranger)).Ok);
        Assert.False((await op.Service.GetCenterUnitsAsync(stranger)).Ok);
        Assert.False((await op.Service.AddCenterServiceAsync(ServiceOf(op, center.CenterId, CenterServiceType.Residencia) with { AmbitoPerfilId = Guid.NewGuid() })).Ok);
        Assert.Single((await op.Service.GetCenterServicesAsync(QueryOf(op, center.CenterId))).Value!.Services);
        Assert.Single((await op.Service.GetCenterServicesAsync(QueryOf(op, other.CenterId))).Value!.Services);
    }
}
