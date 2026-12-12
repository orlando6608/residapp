using Dapper;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Domain.ReturnHome;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using Day = ResidApp.IntegrationTests.TestSupport.DayCenterFixture.Day;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Los casos de uso del regreso a casa del Centro de Día (ADR 0021, script 0130): los dos interruptores, quién puede hacer cada cosa, que los nombres solo salgan al abrir a la persona y quede
/// auditado, la retirada y el borrado de un nombre, y lo que se ve con la función apagada. Las reglas de la base tienen sus propias pruebas (<see cref="RegresoEsquemaTests"/>).
/// </summary>
public class RegresoCasosDeUsoTests
{
    private sealed class FixedIdentity(string subject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(subject));
    }

    private sealed class FixedTenant(TenantScope scope) : ITenantContext
    {
        public Task<TenantScope?> GetAsync(CancellationToken ct = default) => Task.FromResult<TenantScope?>(scope);
    }

    private sealed record Staff(SeededProfile Administracion, SeededProfile Auxiliar, SeededProfile Enfermeria, SeededProfile Medicina, SeededProfile Direccion);

    private static readonly ReturnHomeConfirmations All = new(true, true, true, true);

    /// <summary>Con la sesión de SQL de quien actúa, como en producción: el procedimiento que borra nombres la comprueba.</summary>
    private static ReturnHomeApplicationService Service(SeededProfile profile)
    {
        var connections = new SqlConnectionFactory(TestDatabase.ConnectionString, new FixedTenant(new TenantScope(profile.ExternalSubject, profile.ProfileScopeId)));
        return new ReturnHomeApplicationService(new SqlProfileScopeDirectoryProvider(connections), new FixedIdentity(profile.ExternalSubject), new SqlReturnHomeRepository(connections));
    }

    private static async Task<(Day Center, Staff Staff)> CreateAsync(CenterServiceType type = CenterServiceType.CentroDeDia, bool enable = true)
    {
        var center = await DayCenterFixture.CreateAsync(type);
        async Task<SeededProfile> Add(SystemProfile profile) => await SeedFixture.AddProfileToCenterAsync(profile, CenterId.From(center.CenterId), UnitId.From(center.UnitId));
        var staff = new Staff(await Add(SystemProfile.Administracion), await Add(SystemProfile.Auxiliar), await Add(SystemProfile.Enfermeria), await Add(SystemProfile.Medicina), await Add(SystemProfile.DireccionClinica));
        if (enable)
        {
            Ok(await SwitchAsync(staff.Administracion, ReturnHomeFunction.ComoVuelve, 0, true));
            Ok(await SwitchAsync(staff.Administracion, ReturnHomeFunction.RestriccionEntrega, 0, true));
        }

        return (center, staff);
    }

    private static T Ok<T>(ApplicationResult<T> result)
    {
        Assert.True(result.Ok, result.Error?.Message);
        return result.Value!;
    }

    private static Task<ApplicationResult<int>> SwitchAsync(SeededProfile who, ReturnHomeFunction function, int seen, bool enable, ReturnHomeConfirmations? given = null) =>
        Service(who).SetFunctionAsync(new SetReturnHomeFunctionCommand(who.ProfileScopeId, who.CenterId, function, seen, enable, given ?? All));

    private static Task<ApplicationResult<int>> ModeAsync(SeededProfile who, Guid resident, int seen, ReturnMode mode, bool written = false) =>
        Service(who).SetModeAsync(new SetReturnModeCommand(who.ProfileScopeId, who.CenterId, ResidentId.From(resident), seen, mode, written));

    private static Task<ApplicationResult<Guid>> AddAsync(SeededProfile who, Guid resident, string? name, bool written = true) =>
        Service(who).AddRestrictionAsync(new AddDeliveryRestrictionCommand(who.ProfileScopeId, who.CenterId, ResidentId.From(resident), name, written));

    private static Task<ApplicationResult<bool>> RemoveAsync(SeededProfile who, Guid resident, Guid restriction, bool erase = false) =>
        Service(who).RemoveRestrictionAsync(new DeliveryRestrictionChangeCommand(who.ProfileScopeId, who.CenterId, ResidentId.From(resident), restriction), erase);

    private static Task<ApplicationResult<bool>> EraseAsync(SeededProfile who, Guid resident, Guid restriction) =>
        Service(who).EraseNameAsync(new DeliveryRestrictionChangeCommand(who.ProfileScopeId, who.CenterId, ResidentId.From(resident), restriction));

    private static Task<ApplicationResult<ReturnHomePerson>> OpenAsync(SeededProfile who, Guid resident) =>
        Service(who).OpenPersonAsync(who.ProfileScopeId, who.CenterId, ResidentId.From(resident));

    private static async Task<ReturnHomeDay> ListAsync(SeededProfile who) => Ok(await Service(who).ListDayAsync(who.ProfileScopeId, who.CenterId));

    private static async Task<IReadOnlyList<string>> ActionsAsync(Guid center)
    {
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        return (await db.QueryAsync<string>(
            "SELECT accion_codigo FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE centro_id = @center AND (accion_codigo LIKE N'RETURN[_]%' OR accion_codigo LIKE N'DELIVERY[_]%') ORDER BY ocurrido_en",
            new { center })).ToList();
    }

    private static async Task<int> CountAsync(string sql, object parameters)
    {
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        return await db.ExecuteScalarAsync<int>(sql, parameters);
    }

    [Fact]
    public async Task Los_dos_interruptores_empiezan_apagados_son_independientes_y_cada_uno_exige_sus_confirmaciones()
    {
        var (center, staff) = await CreateAsync(enable: false);
        var admin = staff.Administracion;

        var initial = Ok(await Service(admin).ReadCenterAsync(admin.ProfileScopeId, admin.CenterId));
        Assert.Equal((true, false, false, false), (initial.DayCenter, initial.HowReturns.Active, initial.Restriction.Active, initial.EverOn));
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await SwitchAsync(staff.Enfermeria, ReturnHomeFunction.ComoVuelve, 0, true)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await SwitchAsync(admin, ReturnHomeFunction.ComoVuelve, 0, true, new(true, false, false, false))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await SwitchAsync(admin, ReturnHomeFunction.RestriccionEntrega, 0, true, new(true, true, false, true))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await SwitchAsync(admin, ReturnHomeFunction.RestriccionEntrega, 0, true, new(true, true, true, false))).Error!.Code);

        Assert.Equal(1, Ok(await SwitchAsync(admin, ReturnHomeFunction.ComoVuelve, 0, true, new(true, true, false, false))));
        var onlyHow = Ok(await Service(admin).ReadCenterAsync(admin.ProfileScopeId, admin.CenterId));
        Assert.Equal((true, false), (onlyHow.HowReturns.Active, onlyHow.Restriction.Active));
        Assert.Equal(ApplicationFailureCode.Conflict, (await SwitchAsync(admin, ReturnHomeFunction.ComoVuelve, 0, false)).Error!.Code);
        Assert.Equal(2, Ok(await SwitchAsync(admin, ReturnHomeFunction.ComoVuelve, 1, false)));
        Assert.Equal(["RETURN_MODE_ON", "RETURN_MODE_OFF"], await ActionsAsync(center.CenterId));

        var (_, residence) = await CreateAsync(CenterServiceType.Residencia, enable: false);
        var rejected = await SwitchAsync(residence.Administracion, ReturnHomeFunction.ComoVuelve, 0, true);
        Assert.Equal(ApplicationFailureCode.Conflict, rejected.Error!.Code);
        Assert.Contains("unidad de Centro de Día activa", rejected.Error.Message);
    }

    [Fact]
    public async Task Como_vuelve_lo_anotan_Administracion_y_Enfermeria_y_lo_ve_tambien_el_Auxiliar()
    {
        var (day, staff) = await CreateAsync();
        var who = day.ResidentId;

        Assert.Null(Assert.Single((await ListAsync(staff.Auxiliar)).Entries).Mode);
        foreach (var denied in new[] { staff.Auxiliar, staff.Medicina, staff.Direccion })
        {
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await ModeAsync(denied, who, 0, ReturnMode.Familia)).Error!.Code);
        }

        foreach (var denied in new[] { staff.Medicina, staff.Direccion })
        {
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await OpenAsync(denied, who)).Error!.Code);
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(denied).ListDayAsync(denied.ProfileScopeId, denied.CenterId)).Error!.Code);
        }

        var alone = await ModeAsync(staff.Enfermeria, who, 0, ReturnMode.Solo);
        Assert.Equal(ApplicationFailureCode.InvalidInput, alone.Error!.Code);
        Assert.Contains("consta por escrito", alone.Error.Message);

        Assert.Equal(1, Ok(await ModeAsync(staff.Enfermeria, who, 0, ReturnMode.Familia)));
        Assert.Equal(1, Ok(await ModeAsync(staff.Administracion, who, 1, ReturnMode.Familia)));
        Assert.Equal(ApplicationFailureCode.Conflict, (await ModeAsync(staff.Administracion, who, 0, ReturnMode.Empresa)).Error!.Code);
        Assert.Equal(2, Ok(await ModeAsync(staff.Administracion, who, 1, ReturnMode.Solo, written: true)));

        var seen = Ok(await OpenAsync(staff.Auxiliar, who));
        Assert.Equal((ReturnMode.Solo, 2), (seen.Mode, seen.ModeNumber));
        Assert.Equal(ReturnMode.Solo, Assert.Single((await ListAsync(staff.Auxiliar)).Entries).Mode);

        // Apagar no oculta lo anotado, pero ya no se cambia.
        Ok(await SwitchAsync(staff.Administracion, ReturnHomeFunction.ComoVuelve, 1, false));
        var off = Ok(await OpenAsync(staff.Auxiliar, who));
        Assert.Equal((ReturnMode.Solo, false, true), (off.Mode, off.HowReturnsActive, off.ShowsHowReturns));
        Assert.Contains("no está activada", (await ModeAsync(staff.Administracion, who, 2, ReturnMode.Familia)).Error!.Message);
    }

    [Fact]
    public async Task Lo_anotado_en_una_etapa_de_dia_anterior_no_vale_y_se_puede_anotar_otra_vez_lo_mismo()
    {
        var (day, staff) = await CreateAsync();
        var residenceUnit = await DayCenterFixture.AddOtherServiceWithUnitAsync(day.CenterId, CenterServiceType.Residencia);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
        DateTime DaysAgo(int days) => CenterTime.FromLocal(CenterTime.TodayAt(DateTimeOffset.UtcNow).AddDays(-days).ToDateTime(new TimeOnly(10, 0)), zone).UtcDateTime;

        // Estuvo en el Centro de Día (hace 20 a 10 días), pasó a la Residencia y ha vuelto hoy: lo anotado entonces no vale.
        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            var current = await db.ExecuteScalarAsync<DateTime>("SELECT vigente_desde FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @ResidentId", new { day.ResidentId });
            await db.ExecuteAsync("UPDATE dbo.residentes SET creado_en = DATEADD(DAY, -30, creado_en) WHERE id = @ResidentId", new { day.ResidentId });
            foreach (var (unit, from, to) in new[] { (day.UnitId, DaysAgo(20), DaysAgo(10)), (residenceUnit, DaysAgo(10), current) })
            {
                await db.ExecuteAsync("""
                    INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
                    SELECT TOP (1) NEWID(), residente_id, centro_id, episodio_id, @unit, @from, @to, modificado_en, modificado_por_cuenta_id, modificado_por_perfil
                      FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @ResidentId AND vigente_hasta IS NULL
                    """, new { day.ResidentId, unit, from, to });
            }

            await db.ExecuteAsync("""
                INSERT INTO dbo.regreso_como_vuelve (id, centro_id, residente_id, numero, medio_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @CenterId, @ResidentId, 1, N'FAMILIA', @AccountId, N'ADMINISTRACION', @when)
                """, new { day.CenterId, day.ResidentId, day.AccountId, when = DaysAgo(15) });
        }

        var before = Ok(await OpenAsync(staff.Enfermeria, day.ResidentId));
        Assert.Equal((null, 1), (before.Mode, before.ModeNumber));
        Assert.Null(Assert.Single((await ListAsync(staff.Enfermeria)).Entries).Mode);
        Assert.Equal(2, Ok(await ModeAsync(staff.Enfermeria, day.ResidentId, 1, ReturnMode.Familia)));
        Assert.Equal(ReturnMode.Familia, Ok(await OpenAsync(staff.Enfermeria, day.ResidentId)).Mode);
    }

    [Fact]
    public async Task Los_nombres_solo_salen_al_abrir_a_la_persona_y_abrirlos_queda_auditado_sin_ningun_valor()
    {
        var (day, staff) = await CreateAsync();
        var who = day.ResidentId;
        var id = Ok(await AddAsync(staff.Enfermeria, who, "  Pepa Ficticia Gómez  "));

        var list = await ListAsync(staff.Auxiliar);
        Assert.True(Assert.Single(list.Entries).HasRestriction);
        Assert.DoesNotContain("Pepa", System.Text.Json.JsonSerializer.Serialize(list));
        Assert.Equal(["DELIVERY_RESTRICTION_ADD"], (await ActionsAsync(day.CenterId)).Where(a => !a.EndsWith("_ON")));

        var person = Ok(await OpenAsync(staff.Auxiliar, who));
        var entry = Assert.Single(person.Restrictions);
        Assert.Equal((id, "Pepa Ficticia Gómez", SystemProfile.Enfermeria), (entry.Id, entry.Name, entry.RegisteredBy));

        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        var opened = await db.QuerySingleAsync<(Guid Account, string Profile, Guid Resident, Guid Resource, string Type)>("""
            SELECT cuenta_id, perfil_activo, residente_id, recurso_id, tipo_recurso FROM dbo.eventos_auditoria WITH (NOLOCK)
             WHERE centro_id = @CenterId AND accion_codigo = N'DELIVERY_RESTRICTION_OPEN'
            """, new { day.CenterId });
        Assert.Equal((staff.Auxiliar.AccountId.Value, "AUXILIAR", who, who, "DELIVERY_RESTRICTION"), opened);
    }

    [Theory]
    [InlineData("María-José O’Neill")]
    [InlineData("Joan Puig i Gal·la")]
    [InlineData("Łukasz Ç. d'Ors")]
    [InlineData("Iñaki Güell")]
    public async Task Los_nombres_reales_con_sus_signos_se_guardan_tal_cual(string name)
    {
        var (day, staff) = await CreateAsync();

        Ok(await AddAsync(staff.Administracion, day.ResidentId, name));

        Assert.Equal(name, Assert.Single(Ok(await OpenAsync(staff.Administracion, day.ResidentId)).Restrictions).Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("A")]
    [InlineData("Juan 2")]
    [InlineData("Pedro (hermano)")]
    [InlineData("Ana, la vecina")]
    [InlineData("Primera\nSegunda")]
    [InlineData("Nombre demasiado largo para caber en la casilla de sesenta caracteres")]
    public async Task Un_nombre_con_cifras_signos_o_de_otra_medida_se_rechaza_sin_repetirlo(string name)
    {
        var (day, staff) = await CreateAsync();

        var rejected = await AddAsync(staff.Administracion, day.ResidentId, name);

        Assert.Equal(ApplicationFailureCode.InvalidInput, rejected.Error!.Code);
        Assert.StartsWith("Escribe solo el nombre y los apellidos", rejected.Error.Message);
        Assert.Empty(Ok(await OpenAsync(staff.Administracion, day.ResidentId)).Restrictions);
    }

    [Fact]
    public async Task Anotar_exige_la_declaracion_no_repite_el_nombre_y_admite_cinco_tambien_con_dos_a_la_vez()
    {
        var (day, staff) = await CreateAsync();
        var who = day.ResidentId;

        Assert.Equal(ApplicationFailureCode.InvalidInput, (await AddAsync(staff.Enfermeria, who, "Persona Uno", written: false)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await AddAsync(staff.Auxiliar, who, "Persona Uno")).Error!.Code);
        Ok(await AddAsync(staff.Enfermeria, who, "Persona Úno"));
        Assert.Contains("ya está anotado", (await AddAsync(staff.Enfermeria, who, "persona uno")).Error!.Message);
        foreach (var name in new[] { "Persona Dos", "Persona Tres", "Persona Cuatro" })
        {
            Ok(await AddAsync(staff.Administracion, who, name));
        }

        var both = await Task.WhenAll(AddAsync(staff.Administracion, who, "Persona Cinco"), AddAsync(staff.Enfermeria, who, "Persona Seis"));

        Assert.Single(both, result => result.Ok);
        Assert.Contains("máximo", Assert.Single(both, result => !result.Ok).Error!.Message);
        Assert.Equal(5, Ok(await OpenAsync(staff.Administracion, who)).Restrictions.Count);
    }

    [Fact]
    public async Task Solo_Administracion_retira_y_al_retirar_elige_si_el_nombre_se_borra()
    {
        var (day, staff) = await CreateAsync();
        var who = day.ResidentId;
        var kept = Ok(await AddAsync(staff.Enfermeria, who, "Persona Guardada"));
        var erased = Ok(await AddAsync(staff.Enfermeria, who, "Persona Borrada"));
        var unnamed = Ok(await AddAsync(staff.Enfermeria, who, "Persona Sin Nombre"));
        const string Names = "SELECT COUNT(*) FROM dbo.restriccion_entrega_nombre WHERE restriccion_id = @id";

        Assert.Equal(ApplicationFailureCode.AccessDenied, (await RemoveAsync(staff.Enfermeria, who, kept)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await EraseAsync(staff.Enfermeria, who, unnamed)).Error!.Code);

        Ok(await RemoveAsync(staff.Administracion, who, kept));
        Ok(await RemoveAsync(staff.Administracion, who, erased, erase: true));
        Ok(await EraseAsync(staff.Administracion, who, unnamed));

        Assert.Equal((1, 0, 0), (await CountAsync(Names, new { id = kept }), await CountAsync(Names, new { id = erased }), await CountAsync(Names, new { id = unnamed })));
        var left = Assert.Single(Ok(await OpenAsync(staff.Administracion, who)).Restrictions);
        Assert.Equal((unnamed, null), (left.Id, left.Name));
        Assert.Contains("ya no está como la veías", (await RemoveAsync(staff.Administracion, who, kept)).Error!.Message);
        Assert.Contains("ya no está como la veías", (await EraseAsync(staff.Administracion, who, unnamed)).Error!.Message);
        var actions = await ActionsAsync(day.CenterId);
        Assert.Equal((2, 2), (actions.Count(a => a == "DELIVERY_RESTRICTION_REMOVE"), actions.Count(a => a == "DELIVERY_RESTRICTION_ERASE")));
    }

    [Fact]
    public async Task Apagada_la_restriccion_solo_la_ve_Administracion_que_puede_retirar_pero_no_anotar()
    {
        var (day, staff) = await CreateAsync();
        var who = day.ResidentId;
        var id = Ok(await AddAsync(staff.Enfermeria, who, "Persona Anotada"));
        Ok(await SwitchAsync(staff.Administracion, ReturnHomeFunction.RestriccionEntrega, 1, false));

        foreach (var profile in new[] { staff.Enfermeria, staff.Auxiliar })
        {
            var list = await ListAsync(profile);
            Assert.False(list.ShowsRestriction);
            Assert.False(Assert.Single(list.Entries).HasRestriction);
            var seen = Ok(await OpenAsync(profile, who));
            Assert.False(seen.ShowsRestriction);
            Assert.Empty(seen.Restrictions);
        }

        // El aviso del traslado, sin nombres, también lo ve Enfermería (Orlando, 2026-12-12).
        Assert.True(Ok(await Service(staff.Enfermeria).HasRestrictionAsync(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, ResidentId.From(who))));
        Assert.True(Ok(await Service(staff.Administracion).HasRestrictionAsync(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, ResidentId.From(who))));
        Assert.Single(Ok(await OpenAsync(staff.Administracion, who)).Restrictions);
        Assert.Contains("no está activada", (await AddAsync(staff.Administracion, who, "Otra Persona")).Error!.Message);
        Ok(await RemoveAsync(staff.Administracion, who, id));
        Assert.Empty(Ok(await OpenAsync(staff.Administracion, who)).Restrictions);
    }

    private static async Task GrantUnitAsync(SeededProfile who, Day day, Guid unit)
    {
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        await db.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @CenterId, @unit, SYSUTCDATETIME(), @AccountId)
            """, new { scope = who.ProfileScopeId, day.CenterId, unit, day.AccountId });
    }

    private static async Task MoveAsync(Guid resident, Guid unit)
    {
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        using var move = db.BeginTransaction();
        await db.ExecuteAsync("""
            DECLARE @now DATETIME2(3) = SYSUTCDATETIME(), @current UNIQUEIDENTIFIER =
                (SELECT id FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident AND vigente_hasta IS NULL);
            UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = @now WHERE id = @current;
            INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
            SELECT NEWID(), residente_id, centro_id, episodio_id, @unit, @now, NULL, @now, modificado_por_cuenta_id, modificado_por_perfil
              FROM dbo.intervalos_ubicacion_residente WHERE id = @current;
            """, new { resident, unit }, move);
        move.Commit();
    }

    /// <summary>Nada de lo que se puede hacer sobre una persona sale adelante, ni aparece en la lista del día.</summary>
    private static async Task AssertOutOfReachAsync(SeededProfile who, Guid resident, Guid restriction)
    {
        Assert.DoesNotContain((await ListAsync(who)).Entries, e => e.ResidentId.Value == resident);
        Assert.False((await OpenAsync(who, resident)).Ok);
        Assert.False((await AddAsync(who, resident, "Otra Persona")).Ok);
        Assert.False((await ModeAsync(who, resident, 0, ReturnMode.Familia)).Ok);
        Assert.False((await RemoveAsync(who, resident, restriction)).Ok);
        Assert.False((await EraseAsync(who, resident, restriction)).Ok);
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.restriccion_entrega WHERE residente_id = @resident", new { resident }));
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.restriccion_entrega_nombre WHERE residente_id = @resident", new { resident }));
    }

    [Fact]
    public async Task Quien_pasa_a_la_Residencia_no_sale_ni_se_abre_ni_se_cambia_y_al_volver_conserva_la_restriccion()
    {
        var (day, staff) = await CreateAsync();
        var residence = await DayCenterFixture.AddOtherServiceWithUnitAsync(day.CenterId, CenterServiceType.Residencia);
        var id = Ok(await AddAsync(staff.Administracion, day.ResidentId, "Persona Anotada"));
        await GrantUnitAsync(staff.Administracion, day, residence);
        await GrantUnitAsync(staff.Enfermeria, day, residence);
        await MoveAsync(day.ResidentId, residence);

        await AssertOutOfReachAsync(staff.Administracion, day.ResidentId, id);
        await AssertOutOfReachAsync(staff.Enfermeria, day.ResidentId, id);

        await MoveAsync(day.ResidentId, day.UnitId);
        Assert.Equal("Persona Anotada", Assert.Single(Ok(await OpenAsync(staff.Enfermeria, day.ResidentId)).Restrictions).Name);
    }

    [Fact]
    public async Task El_personal_de_otra_unidad_de_dia_no_lista_ni_abre_ni_anota()
    {
        var (day, staff) = await CreateAsync();
        var otherUnit = Guid.NewGuid();
        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await db.ExecuteAsync("""
                INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, tipo_de_servicio, estado, creado_en)
                VALUES (@otherUnit, @CenterId, @code, N'Segunda sala (ficticia)', N'CENTRO_DE_DIA', 'ACTIVE', SYSUTCDATETIME())
                """, new { otherUnit, day.CenterId, code = $"sala2-{Guid.NewGuid():N}"[..20] });
        }

        var id = Ok(await AddAsync(staff.Administracion, day.ResidentId, "Persona Anotada"));
        foreach (var profile in new[] { SystemProfile.Enfermeria, SystemProfile.Auxiliar })
        {
            var other = await SeedFixture.AddProfileToCenterAsync(profile, CenterId.From(day.CenterId), UnitId.From(otherUnit));
            await AssertOutOfReachAsync(other, day.ResidentId, id);
            // El aviso del traslado solo lo pueden pedir Administración y Enfermería; a nadie de otra unidad le dice que la hay.
            var warned = await Service(other).HasRestrictionAsync(other.ProfileScopeId, other.CenterId, ResidentId.From(day.ResidentId));
            Assert.False(warned.Ok && warned.Value);
        }
    }

    [Fact]
    public async Task Una_persona_de_baja_no_admite_ninguna_operacion()
    {
        var (day, staff) = await CreateAsync();
        var id = Ok(await AddAsync(staff.Administracion, day.ResidentId, "Persona Anotada"));

        var discharged = await EstadoResidenteTests.Build(staff.Administracion.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, ResidentId.From(day.ResidentId), Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, null));
        Assert.True(discharged.Ok, discharged.Error?.Message);

        await AssertOutOfReachAsync(staff.Administracion, day.ResidentId, id);
        await AssertOutOfReachAsync(staff.Enfermeria, day.ResidentId, id);
    }

    [Fact]
    public async Task Fijar_como_vuelve_queda_auditado_una_vez_y_repetirlo_no()
    {
        var (day, staff) = await CreateAsync();

        Assert.Equal(1, Ok(await ModeAsync(staff.Enfermeria, day.ResidentId, 0, ReturnMode.Familia)));
        Assert.Equal(1, Ok(await ModeAsync(staff.Enfermeria, day.ResidentId, 1, ReturnMode.Familia)));

        Assert.Single(await ActionsAsync(day.CenterId), action => action == "RETURN_MODE_SET");
    }

    [Fact]
    public async Task Altas_cambios_y_bajas_a_la_vez_de_personas_distintas_se_guardan_todas()
    {
        var (day, staff) = await CreateAsync();
        var people = new List<Guid> { day.ResidentId };
        for (var i = 2; i <= 8; i++)
        {
            people.Add(await DayCenterFixture.AddResidentAsync(day.AccountId, day.CenterId, day.UnitId, $"Persona {i} (ficticia)"));
        }

        var added = await Task.WhenAll(people.Select(person => Task.Run(() => AddAsync(staff.Enfermeria, person, "Persona Anotada"))));
        Assert.All(added, result => Assert.True(result.Ok, result.Error?.Message));

        var modes = await Task.WhenAll(people.Select(person => Task.Run(() => ModeAsync(staff.Enfermeria, person, 0, ReturnMode.Familia))));
        Assert.All(modes, result => Assert.True(result.Ok, result.Error?.Message));

        var removed = await Task.WhenAll(people.Select((person, i) => Task.Run(() => RemoveAsync(staff.Administracion, person, added[i].Value, erase: i % 2 == 0))));
        Assert.All(removed, result => Assert.True(result.Ok, result.Error?.Message));
    }

    [Theory]
    [InlineData(ReturnHomeFunction.ComoVuelve)]
    [InlineData(ReturnHomeFunction.RestriccionEntrega)]
    public async Task Apagar_una_funcion_mientras_se_guarda_espera_a_que_termine(ReturnHomeFunction function)
    {
        var (day, staff) = await CreateAsync();
        using var blocker = await TestDatabase.ConnectionFactory.OpenAsync();
        using var hold = blocker.BeginTransaction();
        // Con la fila del residente cogida por otra sesión, el guardado se queda a medias: ya ha leído el interruptor y todavía no ha escrito.
        var spid = await blocker.ExecuteScalarAsync<int>("SELECT CAST(@@SPID AS INT)", transaction: hold);
        await blocker.ExecuteAsync("SELECT 1 FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @id", new { id = day.ResidentId }, hold);
        var write = Task.Run(async () => function == ReturnHomeFunction.ComoVuelve
            ? (await ModeAsync(staff.Enfermeria, day.ResidentId, 0, ReturnMode.Familia)).Error?.Message
            : (await AddAsync(staff.Enfermeria, day.ResidentId, "Persona Anotada")).Error?.Message);
        for (var i = 0; i < 100 && await blocker.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.dm_exec_requests WHERE blocking_session_id = @spid", new { spid }, hold) == 0; i++)
        {
            await Task.Delay(100);
        }

        var off = Task.Run(() => SwitchAsync(staff.Administracion, function, 1, false));
        Assert.NotSame(off, await Task.WhenAny(off, Task.Delay(TimeSpan.FromSeconds(2))));
        hold.Commit();

        Assert.Null(await write);
        Ok(await off);
    }

    [Fact]
    public async Task La_linea_del_borrado_de_un_nombre_lleva_la_unidad_y_no_la_ve_una_Administracion_sin_ella()
    {
        var (day, staff) = await CreateAsync();
        var residence = await DayCenterFixture.AddOtherServiceWithUnitAsync(day.CenterId, CenterServiceType.Residencia);
        var elsewhere = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, CenterId.From(day.CenterId), UnitId.From(residence));
        var erased = Ok(await AddAsync(staff.Enfermeria, day.ResidentId, "Persona Borrada"));
        var afterDischarge = Ok(await AddAsync(staff.Enfermeria, day.ResidentId, "Persona Tras La Baja"));
        const string UnitOfErase = "SELECT unidad_id FROM dbo.eventos_auditoria WHERE recurso_id = @id AND accion_codigo = N'DELIVERY_RESTRICTION_ERASE'";

        Ok(await EraseAsync(staff.Administracion, day.ResidentId, erased));

        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(day.UnitId, await db.ExecuteScalarAsync<Guid?>(UnitOfErase, new { id = erased }));
        async Task<bool> SeesEraseAsync(SeededProfile who) =>
            (await new SqlAdministrativeAuditDirectory(TestDatabase.ConnectionFactory).ListAsync(
                new AccountAdministrationAccess(who.ProfileScopeId, who.AccountId, who.CenterId),
                new AdministrativeAuditQuery(DateTime.UtcNow.AddDays(-1), DateTime.UtcNow.AddDays(1), null, null)))
            .Entries.Any(e => e.Action == "DELIVERY_RESTRICTION_ERASE");
        Assert.True(await SeesEraseAsync(staff.Administracion));
        Assert.False(await SeesEraseAsync(elsewhere));

        // De baja ya no tiene unidad: se guarda la última, no ninguna.
        var discharged = await EstadoResidenteTests.Build(staff.Administracion.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, ResidentId.From(day.ResidentId), Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, null));
        Assert.True(discharged.Ok, discharged.Error?.Message);
        var connections = new SqlConnectionFactory(TestDatabase.ConnectionString,
            new FixedTenant(new TenantScope(staff.Administracion.ExternalSubject, staff.Administracion.ProfileScopeId)));
        using (var session = await connections.OpenAsync())
        {
            await session.ExecuteAsync("EXEC dbo.suprimir_nombre_restriccion @CenterId, @Restriction, @AccountId",
                new { CenterId = day.CenterId, Restriction = afterDischarge, AccountId = staff.Administracion.AccountId.Value });
        }

        Assert.Equal(day.UnitId, await db.ExecuteScalarAsync<Guid?>(UnitOfErase, new { id = afterDischarge }));
    }

    [Fact]
    public async Task Ni_otro_centro_ni_una_persona_suspendida_ni_un_residente_no_asignado_salen_ni_se_abren()
    {
        var (day, staff) = await CreateAsync();
        var (_, other) = await CreateAsync();
        var second = await DayCenterFixture.AddResidentAsync(day.AccountId, day.CenterId, day.UnitId, "Segunda persona (ficticia)");
        Ok(await AddAsync(staff.Enfermeria, day.ResidentId, "Persona Anotada"));

        Assert.DoesNotContain((await ListAsync(other.Auxiliar)).Entries, e => e.ResidentId.Value == day.ResidentId);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await OpenAsync(other.Auxiliar, day.ResidentId)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await AddAsync(other.Enfermeria, day.ResidentId, "Intrusa")).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied,
            (await Service(other.Auxiliar).OpenPersonAsync(staff.Auxiliar.ProfileScopeId, staff.Auxiliar.CenterId, ResidentId.From(day.ResidentId))).Error!.Code);

        // Con personas asignadas, el Auxiliar solo ve las suyas.
        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await db.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_residente (id, ambito_perfil_id, centro_id, residente_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @scope, @CenterId, @second, SYSUTCDATETIME(), @AccountId)
                """, new { scope = staff.Auxiliar.ProfileScopeId, day.CenterId, second, day.AccountId });
        }

        Assert.Equal(second, Assert.Single((await ListAsync(staff.Auxiliar)).Entries).ResidentId.Value);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await OpenAsync(staff.Auxiliar, day.ResidentId)).Error!.Code);

        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await db.ExecuteAsync("""
                INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en)
                VALUES (NEWID(), @ResidentId, @CenterId, @UnitId, @AccountId, SYSUTCDATETIME())
                """, new { day.ResidentId, day.CenterId, day.UnitId, day.AccountId });
        }

        Assert.DoesNotContain((await ListAsync(staff.Enfermeria)).Entries, e => e.ResidentId.Value == day.ResidentId);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await OpenAsync(staff.Administracion, day.ResidentId)).Error!.Code);
    }
}
