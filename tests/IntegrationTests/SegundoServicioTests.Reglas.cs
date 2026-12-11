using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Domain.Platform;
using ResidApp.IntegrationTests.TestSupport;

namespace ResidApp.IntegrationTests;

/// <summary>Lo que la base rechaza aunque quien escriba sea su dueño (ADR 0020, script 0127): las reglas del horario de comunicados por servicio y la referencia de una petición repetida.</summary>
public partial class SegundoServicioTests
{
    private static async Task<int> ExecuteAsOwnerAsync(string sql, object parameters)
    {
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        return await owner.ExecuteAsync(sql, parameters);
    }

    private const string InsertSchedule = """
        INSERT INTO dbo.comunicados_horario_centro (centro_id, servicio_codigo, hora_publicacion, margen_minutos, resumen_frecuencia_codigo)
        VALUES (@CenterId, @service, '19:00', 60, N'SEMANAL')
        """;

    private const string InsertScheduleHistory = """
        INSERT INTO dbo.comunicados_horario_centro_historial
            (id, centro_id, hora_anterior, margen_anterior_minutos, hora_nueva, margen_nuevo_minutos, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en, servicio_codigo)
        VALUES (NEWID(), @CenterId, '19:00', 60, '20:00', 60, @AccountId, N'ADMINISTRACION', SYSUTCDATETIME(), @service)
        """;

    [Fact]
    public async Task La_base_no_admite_el_horario_de_un_servicio_que_el_centro_no_ofrece_ni_dos_frecuencias_de_resumen()
    {
        var single = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);

        Assert.Equal(51209, await SqlErrorAsync(() => ExecuteAsOwnerAsync(InsertSchedule, new { single.CenterId, service = "RESIDENCIA" })));
        Assert.Equal(51209, await SqlErrorAsync(() => ExecuteAsOwnerAsync(InsertScheduleHistory, new { single.CenterId, single.AccountId, service = "RESIDENCIA" })));

        var mixed = await CreateMixedAsync();
        var centerId = mixed.Center.CenterId;
        var accountId = mixed.Center.AccountId;
        // La frecuencia del resumen es una por centro: cambiarla en un solo servicio no se admite; en los dos a la vez, sí.
        Assert.Equal(51209, await SqlErrorAsync(() => ExecuteAsOwnerAsync(
            "UPDATE dbo.comunicados_horario_centro SET resumen_frecuencia_codigo = N'DIARIA' WHERE centro_id = @centerId AND servicio_codigo = N'RESIDENCIA'", new { centerId })));
        Assert.Equal(2, await ExecuteAsOwnerAsync("UPDATE dbo.comunicados_horario_centro SET resumen_frecuencia_codigo = N'DIARIA' WHERE centro_id = @centerId", new { centerId }));
        // Con dos servicios, el historial dice de cuál es cada cambio.
        Assert.Equal(51209, await SqlErrorAsync(() => ExecuteAsOwnerAsync(InsertScheduleHistory, new { CenterId = centerId, AccountId = accountId, service = (string?)null })));
        Assert.Equal(1, await ExecuteAsOwnerAsync(InsertScheduleHistory, new { CenterId = centerId, AccountId = accountId, service = "CENTRO_DE_DIA" }));
    }

    [Fact]
    public async Task El_rechazo_de_la_base_por_el_horario_de_un_servicio_se_dice_con_su_texto()
    {
        var single = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);

        var result = await ApplicationResultRunner.RunAsync(() => ExecuteAsOwnerAsync(InsertSchedule, new { single.CenterId, service = "RESIDENCIA" }));

        Assert.False(result.Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, result.Error!.Code);
        Assert.Equal(ApplicationResultRunner.ScheduleServicesMismatchMessage, result.Error.Message);
    }

    [Fact]
    public async Task La_referencia_de_una_peticion_no_se_repite_en_un_centro()
    {
        // El centro mixto de partida ya tiene la RESIDENCIA-0001 y la UNIDAD-0001.
        var mixed = await CreateMixedAsync();
        var centerId = mixed.Center.CenterId;
        var accountId = mixed.Op.AccountId;

        Assert.Equal(2601, await SqlErrorAsync(() => ExecuteAsOwnerAsync("""
            INSERT INTO dbo.servicios_centro_constancia
                (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, N'CENTRO_DE_DIA', 99, 1, N'PETICION_CENTRO', N'RESIDENCIA-0001', N'CORREO', SYSUTCDATETIME(), @accountId, N'PLATAFORMA', SYSUTCDATETIME())
            """, new { centerId, accountId })));
        Assert.Equal(2601, await SqlErrorAsync(() => ExecuteAsOwnerAsync("""
            DECLARE @unit UNIQUEIDENTIFIER = NEWID(), @now DATETIME2(3) = SYSUTCDATETIME();
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio) VALUES (@unit, @centerId, @code, @code, 'ACTIVE', @now, N'RESIDENCIA');
            INSERT INTO dbo.tipos_servicio_unidad
                (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, @unit, 1, N'RESIDENCIA', N'ALTA', N'UNIDAD-0001', N'CORREO', @now, @accountId, N'PLATAFORMA', @now);
            """, new { centerId, accountId, code = Code() })));
    }
}
