using Dapper;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Platform;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>El panel de Plataforma «Servicio» contra la base de datos: centros con dos servicios, cuentas de personal sin Familia, invitaciones y acceso. La base la comparten
/// otras pruebas, así que cada una mira solo las filas de sus propios centros. Va en la colección <c>AvisoCambioCita</c>, como las demás que añaden un servicio.</summary>
[Collection("AvisoCambioCita")]
public class PlataformaPanelTests
{
    private sealed class FixedIdentity(string subject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(subject));
    }

    private sealed record Operator(PlatformAccess Access, PlatformQuery Query, string Subject);

    private static async Task<Operator> CreateOperatorAsync()
    {
        var accountId = Guid.NewGuid();
        var scopeId = Guid.NewGuid();
        var subject = $"test-panel-{Guid.NewGuid():N}"[..28];
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@scopeId, @accountId, @platform, 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId)
            """, new { accountId, subject, scopeId, platform = PlatformCenter.Id });
        return new Operator(new PlatformAccess(scopeId, AccountId.From(accountId)), new PlatformQuery(scopeId, CenterId.From(PlatformCenter.Id)), subject);
    }

    private static SqlPlatformDashboard Reader() => new(TestDatabase.ConnectionFactory);

    private static PlatformDashboardApplicationService Service(string subject) => new(
        new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedIdentity(subject), Reader(), TimeProvider.System);

    private static async Task ExecuteAsync(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private sealed record Person(Guid AccountId, Guid ScopeId, string Subject);

    private static async Task<Person> AddAccountAsync(Guid centerId, string profile, Guid? unitId = null, bool suspended = false)
    {
        var person = new Person(Guid.NewGuid(), Guid.NewGuid(), $"panel-{Guid.NewGuid():N}"[..24]);
        await ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@AccountId, @Subject, @status, SYSUTCDATETIME())
            """, new { person.AccountId, person.Subject, status = suspended ? "SUSPENDED" : "ACTIVE" });
        await AddScopeAsync(person.AccountId, person.ScopeId, centerId, profile, unitId);
        return person;
    }

    private static async Task AddScopeAsync(Guid accountId, Guid scopeId, Guid centerId, string profile, Guid? unitId = null)
    {
        await ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@scopeId, @accountId, @centerId, @profile, 'ACTIVE', SYSUTCDATETIME(), @accountId)
            """, new { scopeId, accountId, centerId, profile });
        if (unitId is { } unit)
        {
            await GrantAsync(accountId, scopeId, centerId, unit);
        }
    }

    private static Task GrantAsync(Guid accountId, Guid scopeId, Guid centerId, Guid unitId) => ExecuteAsync("""
        INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
        VALUES (NEWID(), @scopeId, @centerId, @unitId, SYSUTCDATETIME(), @accountId)
        """, new { accountId, scopeId, centerId, unitId });

    private static Task AddInvitationAsync(Guid accountId, Guid centerId, int daysToExpiry, bool used = false, bool annulled = false) => ExecuteAsync("""
        INSERT INTO dbo.invitaciones_acceso (id, cuenta_id, centro_id, tipo, resumen_token, emitida_en, emitida_por_cuenta_id, perfil_emisor, caduca_en, usada_en, anulada_en)
        VALUES (NEWID(), @accountId, @centerId, 'ALTA', @token, DATEADD(DAY, -10, SYSUTCDATETIME()), @accountId, 'ADMINISTRACION',
                DATEADD(DAY, @daysToExpiry, SYSUTCDATETIME()), CASE WHEN @used = 1 THEN SYSUTCDATETIME() END, CASE WHEN @annulled = 1 THEN SYSUTCDATETIME() END)
        """, new { accountId, centerId, daysToExpiry, used, annulled, token = $"{Guid.NewGuid():N}{Guid.NewGuid():N}" });

    private static async Task<(Guid AccountId, Guid ScopeId)> AdministrationOfAsync(DayCenterFixture.Day center)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT cuenta_id, id FROM dbo.ambitos_perfil WHERE centro_id = @CenterId AND perfil_codigo = 'ADMINISTRACION'", new { center.CenterId });
    }

    /// <summary>La contraseña y, con <paramref name="mobileCode"/>, también el código del móvil: sin él, el personal no puede entrar.</summary>
    private static Task SetAccessAsync(Guid accountId, bool mobileCode = true) => ExecuteAsync("""
        DELETE FROM dbo.credenciales WHERE cuenta_id = @accountId;
        INSERT INTO dbo.credenciales (cuenta_id, hash_contrasena, clave_autenticador, segundo_factor_activo, actualizada_en)
        VALUES (@accountId, N'hash-de-prueba', CASE WHEN @mobileCode = 1 THEN N'CLAVEDEPRUEBA' END, @mobileCode, SYSUTCDATETIME())
        """, new { accountId, mobileCode });

    private static Task LockAsync(Guid accountId, DateTime until) => ExecuteAsync("""
        INSERT INTO dbo.credenciales (cuenta_id, bloqueada_hasta, actualizada_en) VALUES (@accountId, @until, SYSUTCDATETIME())
        """, new { accountId, until = new DateTimeOffset(until) });

    private static Task AddPasskeyAsync(Guid accountId) => ExecuteAsync("""
        INSERT INTO dbo.passkeys (credencial_id, cuenta_id, clave_publica, creada_en, verificada, copia_posible, copiada)
        VALUES (@id, @accountId, 0x01, SYSUTCDATETIME(), 1, 0, 0)
        """, new { accountId, id = Guid.NewGuid().ToByteArray() });

    private static async Task<Guid> AddUnitAsync(Guid centerId, string name)
    {
        var unitId = Guid.NewGuid();
        await ExecuteAsync("""
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@unitId, @centerId, @code, @name, 'ACTIVE', SYSUTCDATETIME(), N'CENTRO_DE_DIA')
            """, new { unitId, centerId, name, code = $"P{unitId:N}"[..20] });
        return unitId;
    }

    private static async Task<PlatformCenterFigures> FiguresAsync(Operator op, Guid centerId) =>
        (await Reader().ReadCentersAsync(op.Access)).Single(c => c.CenterId.Value == centerId);

    [Fact]
    public async Task Un_centro_con_dos_servicios_cuenta_sus_unidades_por_tipo_y_dice_lo_que_ha_quedado_a_medias()
    {
        var op = await CreateOperatorAsync();
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var administration = await AdministrationOfAsync(center);

        var alone = await FiguresAsync(op, center.CenterId);
        // La unidad que crea Plataforma no se concede a nadie (ADR 0020, punto 5).
        var residenceUnit = await DayCenterFixture.AddOtherServiceWithUnitAsync(center.CenterId, CenterServiceType.Residencia);
        var mixed = await FiguresAsync(op, center.CenterId);

        Assert.Equal([CenterServiceType.CentroDeDia], alone.Services);
        Assert.Empty(alone.UnitsWithoutAdministration);
        Assert.False(alone.AdministrationCanEnter);
        Assert.Equal([CenterServiceType.Residencia, CenterServiceType.CentroDeDia], mixed.Services.Order().ToArray());
        Assert.Equal(
            [new PlatformUnitCount(CenterServiceType.Residencia, true, 1), new PlatformUnitCount(CenterServiceType.CentroDeDia, true, 1)],
            mixed.Units.OrderBy(u => u.Type).ToArray());
        Assert.Equal(["Unidad del otro servicio (ficticia)"], mixed.UnitsWithoutAdministration);

        // Con la contraseña sola aún no puede entrar: falta el código del móvil. Con los dos y la unidad asignada ya no falta nada. Una unidad inactiva se cuenta aparte.
        await SetAccessAsync(administration.AccountId, mobileCode: false);
        var passwordOnly = await FiguresAsync(op, center.CenterId);
        await SetAccessAsync(administration.AccountId);
        await GrantAsync(administration.AccountId, administration.ScopeId, center.CenterId, residenceUnit);
        var ready = await FiguresAsync(op, center.CenterId);
        await ExecuteAsync("UPDATE dbo.unidades SET estado = 'INACTIVE' WHERE id = @residenceUnit", new { residenceUnit });
        var inactive = await FiguresAsync(op, center.CenterId);

        Assert.False(passwordOnly.AdministrationCanEnter);
        Assert.True(ready.AdministrationCanEnter);
        Assert.Empty(ready.UnitsWithoutAdministration);
        Assert.Contains(new PlatformUnitCount(CenterServiceType.Residencia, false, 1), inactive.Units);
        Assert.Empty(inactive.UnitsWithoutAdministration);
        Assert.DoesNotContain((await Reader().ReadCentersAsync(op.Access)), c => c.CenterId.Value == PlatformCenter.Id);
    }

    [Fact]
    public async Task Quien_puede_entrar_y_que_unidad_esta_asignada_se_miran_sobre_lo_vigente()
    {
        var op = await CreateOperatorAsync();
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var other = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);
        var first = await AdministrationOfAsync(center);
        await SetAccessAsync(first.AccountId);

        var alone = await FiguresAsync(op, center.CenterId);
        await ExecuteAsync("UPDATE dbo.cuentas SET estado = 'SUSPENDED' WHERE id = @AccountId", new { first.AccountId });
        var suspended = await FiguresAsync(op, center.CenterId);
        var second = await AddAccountAsync(center.CenterId, "ADMINISTRACION", center.UnitId);
        await SetAccessAsync(second.AccountId);
        var withSecond = await FiguresAsync(op, center.CenterId);
        await ExecuteAsync("UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = cuenta_id WHERE id = @ScopeId", new { second.ScopeId });
        var revoked = await FiguresAsync(op, center.CenterId);

        Assert.True(alone.AdministrationCanEnter);
        Assert.False(suspended.AdministrationCanEnter);
        Assert.True(withSecond.AdministrationCanEnter);
        Assert.False(revoked.AdministrationCanEnter);
        Assert.False(revoked.AdministrationOnlyShared);

        // Una unidad que solo tiene Enfermería, o cuya concesión a la Administración se retiró, no la tiene ninguna Administración. Inactiva ya no cuenta.
        var unit = await AddUnitAsync(center.CenterId, "Sala sin Administración");
        await AddAccountAsync(center.CenterId, "ENFERMERIA", unit);
        var nursesOnly = await FiguresAsync(op, center.CenterId);
        await GrantAsync(first.AccountId, first.ScopeId, center.CenterId, unit);
        var granted = await FiguresAsync(op, center.CenterId);
        await ExecuteAsync(
            "UPDATE dbo.ambitos_perfil_unidad SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = concedido_por_cuenta_id WHERE ambito_perfil_id = @ScopeId AND unidad_id = @unit",
            new { first.ScopeId, unit });
        var withdrawn = await FiguresAsync(op, center.CenterId);
        await ExecuteAsync("UPDATE dbo.unidades SET estado = 'INACTIVE' WHERE id = @unit", new { unit });
        var inactive = await FiguresAsync(op, center.CenterId);

        Assert.Equal(["Sala sin Administración"], nursesOnly.UnitsWithoutAdministration);
        Assert.Empty(granted.UnitsWithoutAdministration);
        Assert.Equal(["Sala sin Administración"], withdrawn.UnitsWithoutAdministration);
        Assert.Empty(inactive.UnitsWithoutAdministration);

        // Si la única Administración trabaja además en otro centro, el acceso se le devuelve desde «Cuentas de varios centros».
        await AddScopeAsync(first.AccountId, Guid.NewGuid(), other.CenterId, "ADMINISTRACION", other.UnitId);
        Assert.True((await FiguresAsync(op, center.CenterId)).AdministrationOnlyShared);
    }

    [Fact]
    public async Task El_aviso_de_cuentas_de_varios_centros_solo_cuenta_centros_activos_y_quien_todavia_no_puede_entrar()
    {
        var op = await CreateOperatorAsync();
        var closed = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var alsoClosed = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var open = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        await ExecuteAsync("UPDATE dbo.centros SET estado = 'INACTIVE' WHERE id IN (@first, @second)", new { first = closed.CenterId, second = alsoClosed.CenterId });
        // Con una fecha del año 2000, solo entran las invitaciones que crea esta prueba: el recuento es de todo el servicio.
        var then = new DateTime(2000, 6, 1, 0, 0, 0, DateTimeKind.Utc);
        async Task<int> CountAsync() => (await Reader().ReadInvitationsAsync(op.Access, then)).ExpiredSeveralCenters;
        // Con «mobileCode» null la cuenta no tiene contraseña; si no, la tiene, con o sin el código del móvil.
        async Task AddOldInvitationAsync(Guid first, Guid second, string profile = "ENFERMERIA", bool? mobileCode = null)
        {
            var person = await AddAccountAsync(first, profile);
            await AddScopeAsync(person.AccountId, Guid.NewGuid(), second, profile);
            if (mobileCode is { } code)
            {
                await SetAccessAsync(person.AccountId, code);
            }

            await ExecuteAsync("""
                INSERT INTO dbo.invitaciones_acceso (id, cuenta_id, centro_id, tipo, resumen_token, emitida_en, emitida_por_cuenta_id, perfil_emisor, caduca_en)
                VALUES (NEWID(), @AccountId, @platform, 'ALTA', @token, '2000-04-01', @AccountId, 'PLATAFORMA', '2000-05-01')
                """, new { person.AccountId, platform = PlatformCenter.Id, token = $"{Guid.NewGuid():N}{Guid.NewGuid():N}" });
        }

        var before = await CountAsync();
        await AddOldInvitationAsync(closed.CenterId, alsoClosed.CenterId);
        var bothClosed = await CountAsync();
        await AddOldInvitationAsync(closed.CenterId, open.CenterId);
        var oneOpen = await CountAsync();

        // El personal con la contraseña sola aún no puede entrar; con el código del móvil, o siendo de familia con contraseña, ya puede.
        await AddOldInvitationAsync(closed.CenterId, open.CenterId, mobileCode: false);
        var halfway = await CountAsync();
        await AddOldInvitationAsync(closed.CenterId, open.CenterId, mobileCode: true);
        await AddOldInvitationAsync(closed.CenterId, open.CenterId, "FAMILIAR", mobileCode: false);
        var able = await CountAsync();

        Assert.Equal(before, bothClosed);
        Assert.Equal(before + 1, oneOpen);
        Assert.Equal(before + 2, halfway);
        Assert.Equal(before + 2, able);
    }

    [Fact]
    public async Task Las_cuentas_son_solo_de_personal_cada_una_en_un_solo_grupo_y_con_dos_perfiles_cuenta_una_vez()
    {
        var op = await CreateOperatorAsync();
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var other = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);

        var nurse = await AddAccountAsync(center.CenterId, "ENFERMERIA", center.UnitId);
        await AddScopeAsync(nurse.AccountId, Guid.NewGuid(), center.CenterId, "AUXILIAR", center.UnitId);
        await AddAccountAsync(center.CenterId, "MEDICINA");
        await AddAccountAsync(center.CenterId, "AUXILIAR", center.UnitId, suspended: true);
        await AddAccountAsync(center.CenterId, "FAMILIAR");
        var gone = await AddAccountAsync(center.CenterId, "ENFERMERIA", center.UnitId);
        await ExecuteAsync("UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = cuenta_id WHERE id = @ScopeId", new { gone.ScopeId });
        // Quien tiene un perfil con unidad y otro sin ella cuenta como «sin unidades».
        var half = await AddAccountAsync(center.CenterId, "ENFERMERIA", center.UnitId);
        await AddScopeAsync(half.AccountId, Guid.NewGuid(), center.CenterId, "MEDICINA");
        // La enfermera trabaja además en otro centro.
        await AddScopeAsync(nurse.AccountId, Guid.NewGuid(), other.CenterId, "ENFERMERIA", other.UnitId);

        var accounts = await Reader().ReadAccountsAsync(op.Access, DateTime.UtcNow);
        var row = accounts.Centers.Single(c => c.CenterId.Value == center.CenterId);

        // Activas: la Administración del alta y la enfermera. Sin unidades: la de Medicina y quien tiene un perfil sin ella. Suspendida: el auxiliar. Ni la familia ni el perfil retirado.
        Assert.Equal((2, 1, 2), (row.Active, row.Suspended, row.WithoutUnits));
        Assert.Equal(1, row.ByProfile[SystemProfile.Administracion]);
        Assert.Equal(2, row.ByProfile[SystemProfile.Enfermeria]);
        Assert.Equal(2, row.ByProfile[SystemProfile.Auxiliar]);
        Assert.Equal(2, row.ByProfile[SystemProfile.Medicina]);
        Assert.DoesNotContain(SystemProfile.Familiar, row.ByProfile.Keys);
        Assert.True(accounts.InSeveralCenters >= 1);
        Assert.True(accounts.Total >= 4);
    }

    [Fact]
    public async Task Las_invitaciones_sin_usar_separan_las_caducadas_que_solo_puede_volver_a_crear_Plataforma()
    {
        var op = await CreateOperatorAsync();
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var other = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);
        var administration = await AdministrationOfAsync(center);
        var severalBefore = (await Reader().ReadInvitationsAsync(op.Access, DateTime.UtcNow)).ExpiredSeveralCenters;

        await AddInvitationAsync(administration.AccountId, center.CenterId, daysToExpiry: -2);
        var nurse = await AddAccountAsync(center.CenterId, "ENFERMERIA", center.UnitId);
        await AddInvitationAsync(nurse.AccountId, center.CenterId, daysToExpiry: -1);
        var doctor = await AddAccountAsync(center.CenterId, "MEDICINA", center.UnitId);
        await AddInvitationAsync(doctor.AccountId, center.CenterId, daysToExpiry: 2);
        // No cuentan: usada, anulada, de una cuenta suspendida y de la familia.
        var used = await AddAccountAsync(center.CenterId, "AUXILIAR", center.UnitId);
        await AddInvitationAsync(used.AccountId, center.CenterId, daysToExpiry: -1, used: true);
        var annulled = await AddAccountAsync(center.CenterId, "AUXILIAR", center.UnitId);
        await AddInvitationAsync(annulled.AccountId, center.CenterId, daysToExpiry: -1, annulled: true);
        var suspended = await AddAccountAsync(center.CenterId, "AUXILIAR", center.UnitId, suspended: true);
        await AddInvitationAsync(suspended.AccountId, center.CenterId, daysToExpiry: -1);
        var family = await AddAccountAsync(center.CenterId, "FAMILIAR");
        await AddInvitationAsync(family.AccountId, center.CenterId, daysToExpiry: -1);
        // Una Administración de dos centros: Plataforma la vuelve a crear desde «Cuentas de varios centros», no desde la ficha.
        var shared = await AddAccountAsync(center.CenterId, "ADMINISTRACION", center.UnitId);
        await AddScopeAsync(shared.AccountId, Guid.NewGuid(), other.CenterId, "ADMINISTRACION", other.UnitId);
        await AddInvitationAsync(shared.AccountId, PlatformCenter.Id, daysToExpiry: -3);

        var invitations = await Reader().ReadInvitationsAsync(op.Access, DateTime.UtcNow);
        var row = invitations.Centers.Single(c => c.CenterId.Value == center.CenterId);
        var otherRow = invitations.Centers.Single(c => c.CenterId.Value == other.CenterId);

        Assert.Equal((1, 3, 1), (row.Pending, row.Expired, row.ExpiredAdministration));
        Assert.Equal((0, 1, 0), (otherRow.Pending, otherRow.Expired, otherRow.ExpiredAdministration));
        Assert.True(invitations.ExpiredSeveralCenters >= severalBefore + 1);
        Assert.True(invitations.Pending >= 1);
        Assert.True(invitations.Expired >= 3);

        // Con la contraseña sola sigue sin poder entrar y se avisa; quien ya puede entrar no genera aviso, aunque su invitación caducada se siga contando.
        await SetAccessAsync(administration.AccountId, mobileCode: false);
        var halfway = (await Reader().ReadInvitationsAsync(op.Access, DateTime.UtcNow)).Centers.Single(c => c.CenterId.Value == center.CenterId);
        await SetAccessAsync(administration.AccountId);
        var done = (await Reader().ReadInvitationsAsync(op.Access, DateTime.UtcNow)).Centers.Single(c => c.CenterId.Value == center.CenterId);
        Assert.Equal((3, 1), (halfway.Expired, halfway.ExpiredAdministration));
        Assert.Equal((3, 0), (done.Expired, done.ExpiredAdministration));

        // Las dos pantallas a las que llevan los avisos dicen cuál caducó.
        var directory = new SqlPlatformCenterDirectory(TestDatabase.ConnectionFactory);
        var detail = await directory.FindAsync(op.Access, CenterId.From(center.CenterId));
        var accounts = await directory.ListMultiCenterAccountsAsync(op.Access, DateTime.UtcNow);
        Assert.NotNull(detail!.Administrations.Single(a => a.ProfileScopeId == administration.ScopeId).ExpiredInvitationAt);
        var listed = accounts.Single(a => a.AccountId.Value == shared.AccountId);
        Assert.NotNull(listed.ExpiredInvitationAt);
        Assert.Null(listed.LiveInvitationExpiresAt);
    }

    [Fact]
    public async Task La_lista_de_cuentas_con_varios_centros_solo_lleva_perfiles_activos_de_centros_distintos_sin_la_propia_y_en_orden()
    {
        var op = await CreateOperatorAsync();
        var one = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var two = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);
        // Dos centros y tres perfiles; suspendida, sigue en la lista para poder reactivarla.
        var last = await AddAccountAsync(one.CenterId, "MEDICINA");
        await AddScopeAsync(last.AccountId, Guid.NewGuid(), one.CenterId, "ENFERMERIA");
        await AddScopeAsync(last.AccountId, Guid.NewGuid(), two.CenterId, "AUXILIAR");
        var first = await AddAccountAsync(one.CenterId, "ENFERMERIA", suspended: true);
        await AddScopeAsync(first.AccountId, Guid.NewGuid(), two.CenterId, "ENFERMERIA");
        await ExecuteAsync("UPDATE dbo.cuentas SET nombre_visible = @name WHERE id = @AccountId", new { name = "Zoe (ficticia)", last.AccountId });
        await ExecuteAsync("UPDATE dbo.cuentas SET nombre_visible = @name WHERE id = @AccountId", new { name = "ana (ficticia)", first.AccountId });
        // Fuera: dos perfiles en un solo centro, el segundo centro revocado y la propia cuenta.
        var sameCenter = await AddAccountAsync(one.CenterId, "MEDICINA");
        await AddScopeAsync(sameCenter.AccountId, Guid.NewGuid(), one.CenterId, "ENFERMERIA");
        var revoked = await AddAccountAsync(one.CenterId, "ENFERMERIA");
        var revokedScope = Guid.NewGuid();
        await AddScopeAsync(revoked.AccountId, revokedScope, two.CenterId, "ENFERMERIA");
        await ExecuteAsync("UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @AccountId WHERE id = @revokedScope",
            new { revoked.AccountId, revokedScope });
        await AddScopeAsync(op.Access.AccountId.Value, Guid.NewGuid(), one.CenterId, "ADMINISTRACION");

        var listed = (await new SqlPlatformCenterDirectory(TestDatabase.ConnectionFactory).ListMultiCenterAccountsAsync(op.Access, DateTime.UtcNow)).ToList();

        var mine = new[] { first.AccountId, last.AccountId, sameCenter.AccountId, revoked.AccountId, op.Access.AccountId.Value };
        Assert.Equal([first.AccountId, last.AccountId], listed.Select(a => a.AccountId.Value).Where(mine.Contains));
        Assert.False(listed.Single(a => a.AccountId.Value == first.AccountId).Active);
        var scopes = listed.Single(a => a.AccountId.Value == last.AccountId).Scopes;
        Assert.Equal(3, scopes.Count);
        // Por centro y, dentro de cada uno, por perfil; cada perfil con el servicio de su centro.
        Assert.Equal(scopes.OrderBy(s => s.CenterName, StringComparer.CurrentCultureIgnoreCase).Select(s => s.CenterName), scopes.Select(s => s.CenterName));
        Assert.Equal([SystemProfile.Enfermeria, SystemProfile.Medicina], scopes.Where(s => s.Profile != SystemProfile.Auxiliar).Select(s => s.Profile));
        Assert.All(scopes, s => Assert.Equal(s.Profile == SystemProfile.Auxiliar ? CenterServiceType.Residencia : CenterServiceType.CentroDeDia, Assert.Single(s.Services!)));
    }

    [Fact]
    public async Task Las_cuentas_bloqueadas_y_las_passkeys_son_solo_de_personal_y_el_bloqueo_pasado_no_cuenta()
    {
        var op = await CreateOperatorAsync();
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        // Una hora muy adelantada: solo siguen vigentes los bloqueos de esta prueba, aunque otras bloqueen cuentas a la vez.
        var now = new DateTime(2200, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var before = (await Reader().ReadAccountsAsync(op.Access, now)).Locked;
        var nurse = await AddAccountAsync(center.CenterId, "ENFERMERIA", center.UnitId);
        var medic = await AddAccountAsync(center.CenterId, "MEDICINA", center.UnitId);
        var family = await AddAccountAsync(center.CenterId, "FAMILIAR");

        await LockAsync(nurse.AccountId, now.AddMinutes(15));
        await LockAsync(medic.AccountId, now.AddMinutes(-1));
        await LockAsync(family.AccountId, now.AddMinutes(15));
        // Plataforma no es personal de un centro, y quien trabaja en dos centros cuenta una vez.
        await LockAsync(op.Access.AccountId.Value, now.AddMinutes(15));
        var other = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);
        await AddScopeAsync(nurse.AccountId, Guid.NewGuid(), other.CenterId, "ENFERMERIA", other.UnitId);
        // Dos passkeys de la misma persona cuentan una cuenta.
        await AddPasskeyAsync(nurse.AccountId);
        await AddPasskeyAsync(nurse.AccountId);
        await AddPasskeyAsync(family.AccountId);
        var accounts = await Reader().ReadAccountsAsync(op.Access, now);

        Assert.Equal(before + 1, accounts.Locked);
        Assert.Equal(1, accounts.Centers.Single(c => c.CenterId.Value == center.CenterId).WithPasskey);
        Assert.True(accounts.WithPasskey >= 1);
    }

    // «cambioDeDia»: la hora UTC en la que en Madrid empieza el día siguiente, en verano y en invierno.
    [Theory]
    [InlineData(7, 22)]
    [InlineData(1, 23)]
    public async Task Los_accesos_se_cuentan_por_dia_de_la_peninsula_y_tipo_sin_bloqueos_ni_otros_eventos(int month, int cambioDeDia)
    {
        var op = await CreateOperatorAsync();
        var sessionId = Guid.NewGuid();
        await ExecuteAsync("""
            INSERT INTO dbo.sesiones (id, cuenta_id, creada_en, caduca_en, ultima_actividad_en)
            VALUES (@sessionId, @account, SYSUTCDATETIME(), DATEADD(HOUR, 1, SYSUTCDATETIME()), SYSUTCDATETIME())
            """, new { sessionId, account = op.Access.AccountId.Value });
        var log = new SqlAccessEventLog(TestDatabase.ConnectionFactory);
        // Un día al azar: los eventos no se pueden borrar y se acumulan entre ejecuciones, así que se mira la diferencia.
        var day = new DateOnly(1998 + Random.Shared.Next(20), month, 3 + Random.Shared.Next(25));
        DateTime At(DateOnly date, int hour, int minute = 0) => date.ToDateTime(new TimeOnly(hour, minute), DateTimeKind.Utc);
        Task RecordAsync(AccessEventType type, DateTime at) => log.RecordAsync(type, op.Access.AccountId, sessionId, "203.0.113.7", at);
        async Task<Dictionary<(DateOnly, AccessEventType), int>> CountsAsync() =>
            (await Reader().ReadAccessCountsAsync(op.Access, day, day.AddDays(1))).ToDictionary(c => (c.Day, c.Type), c => c.Count);
        var before = await CountsAsync();

        foreach (var type in new[]
                 {
                     AccessEventType.Entrada, AccessEventType.EntradaPasskey, AccessEventType.ContrasenaFallida, AccessEventType.SegundoFactorFallido,
                     AccessEventType.PasskeyFallida, AccessEventType.InvitacionNoValida, AccessEventType.Bloqueo, AccessEventType.SesionCerrada,
                 })
        {
            await RecordAsync(type, At(day, 10));
        }

        await RecordAsync(AccessEventType.ContrasenaFallida, At(day.AddDays(-1), cambioDeDia - 1, 59));
        await RecordAsync(AccessEventType.ContrasenaFallida, At(day.AddDays(-1), cambioDeDia));
        await RecordAsync(AccessEventType.Entrada, At(day, cambioDeDia));
        // Ya es en Madrid el día de después del último pedido.
        await RecordAsync(AccessEventType.Entrada, At(day.AddDays(1), cambioDeDia));
        // Un intento sin cuenta (un usuario que no existe) también cuenta.
        await log.RecordAsync(AccessEventType.InvitacionNoValida, null, null, "203.0.113.7", At(day, 11));
        var added = (await CountsAsync())
            .Select(c => (c.Key, Count: c.Value - before.GetValueOrDefault(c.Key)))
            .Where(c => c.Count != 0)
            .ToDictionary(c => c.Key, c => c.Count);

        Assert.Equal(
            new Dictionary<(DateOnly, AccessEventType), int>
            {
                [(day, AccessEventType.Entrada)] = 1,
                [(day, AccessEventType.EntradaPasskey)] = 1,
                [(day, AccessEventType.ContrasenaFallida)] = 2,
                [(day, AccessEventType.SegundoFactorFallido)] = 1,
                [(day, AccessEventType.PasskeyFallida)] = 1,
                [(day, AccessEventType.InvitacionNoValida)] = 2,
                [(day.AddDays(1), AccessEventType.Entrada)] = 1,
            }.OrderBy(c => c.Key).ToList(),
            added.OrderBy(c => c.Key).ToList());
    }

    [Fact]
    public async Task Solo_Plataforma_lee_el_panel()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var administration = await AdministrationOfAsync(center);
        var asAdministration = Service(center.AdminSubject);
        var forged = new PlatformQuery(administration.ScopeId, CenterId.From(center.CenterId));
        var op = await CreateOperatorAsync();

        var centers = await asAdministration.ReadCentersAsync(forged);
        var accounts = await asAdministration.ReadAccountsAsync(forged);
        var invitations = await asAdministration.ReadInvitationsAsync(forged);
        var accesses = await asAdministration.ReadAccessCountsAsync(forged, new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 10));

        Assert.All(new[] { centers.Error, accounts.Error, invitations.Error, accesses.Error }, error => Assert.Equal(ApplicationFailureCode.AccessDenied, error!.Code));
        // Y con el ámbito de Plataforma de otra cuenta, tampoco.
        Assert.False((await asAdministration.ReadCentersAsync(op.Query)).Ok);
        Assert.True((await Service(op.Subject).ReadCentersAsync(op.Query)).Ok);
        await Assert.ThrowsAsync<ResidApp.Application.Errors.AccessDeniedException>(
            () => Reader().ReadCentersAsync(new PlatformAccess(administration.ScopeId, AccountId.From(administration.AccountId))));
    }
}
