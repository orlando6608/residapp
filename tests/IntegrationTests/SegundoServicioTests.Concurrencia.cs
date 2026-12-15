using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Platform;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using Day = ResidApp.IntegrationTests.TestSupport.DayCenterFixture.Day;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Dos operaciones a la vez sobre los servicios y las unidades de un centro (ADR 0020). La primera se deja a medias, con su transacción abierta (o se retiene la fila del centro, si es la aplicación quien
/// abre las dos); la segunda tiene que esperar y, al confirmar la primera, decidir con lo que ha quedado escrito y no con lo que había antes.
/// </summary>
public partial class SegundoServicioTests
{
    private static object ServiceRequest(Operator op, Guid centerId, string service) => new
    {
        centro_id = centerId, servicio_codigo = service, canal_codigo = "CORREO", recibida_en = DateTime.UtcNow.AddMinutes(-5), cuenta_id = op.AccountId,
    };

    private static object UnitRequest(Operator op, Guid centerId, Guid unitId, string type) => new
    {
        centro_id = centerId, unidad_id = unitId, codigo = Code(), nombre = $"Unidad {Code()} (ficticia)", tipo_codigo = type, canal_codigo = "TELEFONO",
        recibida_en = DateTime.UtcNow.AddMinutes(-5), cuenta_id = op.AccountId,
    };

    /// <summary>Como <see cref="RequestAsync"/>, pero dentro de una transacción que queda abierta.</summary>
    private static async Task<string> PendingRequestAsync(SqlConnection connection, SqlTransaction transaction, string procedure, object parameters)
    {
        var values = new DynamicParameters(parameters);
        values.Add("referencia", dbType: DbType.String, size: 40, direction: ParameterDirection.Output);
        await connection.ExecuteAsync(procedure, values, transaction, commandType: CommandType.StoredProcedure);
        return values.Get<string>("referencia");
    }

    private static async Task AssertWaitsAsync(params Task[] others)
    {
        await Task.Delay(1500);
        Assert.All(others, other => Assert.False(other.IsCompleted, "Tiene que esperar a la operación que está a medias"));
    }

    private static async Task<int> RejectedWithAsync(Task action) => (await Assert.ThrowsAsync<SqlException>(() => action.WaitAsync(TimeSpan.FromSeconds(30)))).Number;

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task El_mismo_servicio_anadido_dos_veces_a_la_vez_entra_una_sola()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var op = await CreateOperatorAsync();
        using var first = await OpenAsAsync(op);
        using var pending = first.BeginTransaction();
        await PendingRequestAsync(first, pending, "dbo.anadir_servicio_centro", ServiceRequest(op, center.CenterId, "RESIDENCIA"));

        var second = Task.Run(() => AddServiceAsync(op, center.CenterId, "RESIDENCIA"));
        await AssertWaitsAsync(second);
        pending.Commit();

        Assert.Equal(51200, await RejectedWithAsync(second));
        Assert.Equal("1|1", await ScalarAsync<string>("""
            SELECT CONCAT((SELECT COUNT(*) FROM dbo.servicios_centro_constancia WHERE centro_id = @CenterId AND motivo_codigo = N'PETICION_CENTRO'), '|',
                          (SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @CenterId AND accion_codigo = N'CENTER_SERVICE_ADD'))
            """, new { center.CenterId }));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Dos_unidades_nuevas_a_la_vez_no_repiten_la_referencia_de_la_peticion()
    {
        var mixed = await CreateMixedAsync();
        var centerId = mixed.Center.CenterId;
        using var first = await OpenAsAsync(mixed.Op);
        using var pending = first.BeginTransaction();
        var firstReference = await PendingRequestAsync(first, pending, "dbo.crear_unidad_plataforma", UnitRequest(mixed.Op, centerId, Guid.NewGuid(), "RESIDENCIA"));

        var second = Task.Run(() => CreatePlatformUnitAsync(mixed.Op, centerId, Guid.NewGuid(), "RESIDENCIA"));
        await AssertWaitsAsync(second);
        pending.Commit();

        // La del centro mixto de partida es la UNIDAD-0001.
        Assert.Equal("UNIDAD-0002", firstReference);
        Assert.Equal("UNIDAD-0003", await second.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    // El nombre no tiene un índice único que lo respalde: solo lo protege el bloqueo del centro.
    [Theory]
    [InlineData(true, 51210)]
    [InlineData(false, 51211)]
    [Trait("Categoria", "Concurrencia")]
    public async Task Dos_unidades_nuevas_a_la_vez_no_repiten_el_codigo_ni_el_nombre(bool sameCode, int expected)
    {
        var mixed = await CreateMixedAsync();
        var centerId = mixed.Center.CenterId;
        var code = Code();
        var name = $"Unidad {Code()} (ficticia)";
        using var first = await OpenAsAsync(mixed.Op);
        using var pending = first.BeginTransaction();
        await PendingRequestAsync(first, pending, "dbo.crear_unidad_plataforma", new
        {
            centro_id = centerId, unidad_id = Guid.NewGuid(), codigo = code, nombre = name, tipo_codigo = "RESIDENCIA", canal_codigo = "TELEFONO",
            recibida_en = DateTime.UtcNow.AddMinutes(-5), cuenta_id = mixed.Op.AccountId,
        });

        var second = Task.Run(() => CreatePlatformUnitAsync(mixed.Op, centerId, Guid.NewGuid(), "RESIDENCIA", sameCode ? code : null, sameCode ? null : name));
        await AssertWaitsAsync(second);
        pending.Commit();

        Assert.Equal(expected, await RejectedWithAsync(second));
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @centerId AND (codigo = @code OR nombre_visible = @name)", new { centerId, code, name }));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Una_unidad_nueva_de_Plataforma_y_un_cambio_de_nombre_de_la_Administracion_a_la_vez_no_repiten_el_nombre()
    {
        var mixed = await CreateMixedAsync();
        var center = mixed.Center;
        var admin = await StaffAsync(SystemProfile.Administracion, center.CenterId, center.AccountId, center.UnitId);
        var name = $"Unidad {Code()} (ficticia)";
        using var first = await OpenAsAsync(mixed.Op);
        using var pending = first.BeginTransaction();
        await PendingRequestAsync(first, pending, "dbo.crear_unidad_plataforma", new
        {
            centro_id = center.CenterId, unidad_id = Guid.NewGuid(), codigo = Code(), nombre = name, tipo_codigo = "RESIDENCIA", canal_codigo = "TELEFONO",
            recibida_en = DateTime.UtcNow.AddMinutes(-5), cuenta_id = mixed.Op.AccountId,
        });

        var rename = Task.Run(() => new SqlCenterStructureRepository(TestDatabase.ConnectionFactory).RenameUnitAsync(AccessOf(admin), UnitId.From(center.UnitId), name));
        await AssertWaitsAsync(rename);
        pending.Commit();

        Assert.Equal("UNIT_NAME_TAKEN", (await Assert.ThrowsAsync<DomainValidationException>(() => rename.WaitAsync(TimeSpan.FromSeconds(30)))).Message);
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @CenterId AND nombre_visible = @name", new { center.CenterId, name }));
    }

    // Crear una unidad leía unidades y constancias sin buscar por el centro y tropezaba con las de otro que se estaba corrigiendo: las dos operaciones se interbloqueaban (error 1205, script 0133).
    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Corregir_el_servicio_de_unos_centros_y_crear_unidades_en_otros_a_la_vez_no_se_estorban()
    {
        var op = await CreateOperatorAsync();
        var corrected = new List<SeededProfile>();
        var growing = new List<Day>();
        for (var i = 0; i < 4; i++)
        {
            corrected.Add(await SeedFixture.CreateProfileAsync(SystemProfile.Administracion));
            growing.Add(await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia));
        }

        await Task.WhenAll(
            corrected.Select(center => Task.Run(async () =>
            {
                using var connection = await OpenAsAsync(op);
                foreach (var type in new[] { "CENTRO_DE_DIA", "RESIDENCIA", "CENTRO_DE_DIA", "RESIDENCIA", "CENTRO_DE_DIA" })
                {
                    await connection.ExecuteAsync("EXEC dbo.corregir_servicio_centro @centerId, @type, @AccountId", new { centerId = center.CenterId.Value, type, op.AccountId });
                }
            })).Concat(growing.Select(center => Task.Run(async () =>
            {
                await AddServiceAsync(op, center.CenterId, "RESIDENCIA");
                for (var i = 0; i < 5; i++)
                {
                    await CreatePlatformUnitAsync(op, center.CenterId, Guid.NewGuid(), i % 2 == 0 ? "RESIDENCIA" : "CENTRO_DE_DIA");
                }
            }))));

        Assert.Equal(4, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.unidades WHERE centro_id IN @ids AND tipo_de_servicio = N'CENTRO_DE_DIA'", new { ids = corrected.Select(c => c.CenterId.Value) }));
        Assert.Equal(20, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.tipos_servicio_unidad WHERE centro_id IN @ids AND referencia_solicitud LIKE N'UNIDAD-%'", new { ids = growing.Select(c => c.CenterId) }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Categoria", "Concurrencia")]
    public async Task La_baja_de_un_servicio_y_una_unidad_nueva_de_ese_servicio_a_la_vez_no_dejan_una_unidad_sin_servicio(bool unitFirst)
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var op = await CreateOperatorAsync();
        await AddServiceAsync(op, center.CenterId, "RESIDENCIA");
        using var first = await OpenAsAsync(op);
        using var pending = first.BeginTransaction();
        await (unitFirst
            ? PendingRequestAsync(first, pending, "dbo.crear_unidad_plataforma", UnitRequest(op, center.CenterId, Guid.NewGuid(), "RESIDENCIA"))
            : PendingRequestAsync(first, pending, "dbo.quitar_servicio_centro", ServiceRequest(op, center.CenterId, "RESIDENCIA")));

        Task second = unitFirst
            ? Task.Run(() => RemoveServiceAsync(op, center.CenterId, "RESIDENCIA"))
            : Task.Run(() => CreatePlatformUnitAsync(op, center.CenterId, Guid.NewGuid(), "RESIDENCIA"));
        await AssertWaitsAsync(second);
        pending.Commit();

        // Con la unidad por delante, el servicio ya no se puede quitar; con la baja por delante, el centro se ha quedado con uno y no admite unidades de Plataforma.
        Assert.Equal(unitFirst ? 51203 : 51213, await RejectedWithAsync(second));
        Assert.Equal(unitFirst ? "2|1" : "1|0", await ScalarAsync<string>("""
            SELECT CONCAT((SELECT COUNT(*) FROM dbo.servicios_centro WHERE centro_id = @CenterId), '|',
                          (SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @CenterId AND tipo_de_servicio = N'RESIDENCIA'))
            """, new { center.CenterId }));
    }

    /// <summary>Un centro de Residencia al que se añade el Centro de Día con dos unidades vacías, con la asistencia encendida por una Administración que las tiene todas.</summary>
    private static async Task<(Day Center, Operator Op, SeededProfile Admin, Guid First, Guid Second)> TwoDayUnitsAsync()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);
        var op = await CreateOperatorAsync();
        await AddServiceAsync(op, center.CenterId, "CENTRO_DE_DIA");
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await CreatePlatformUnitAsync(op, center.CenterId, first, "CENTRO_DE_DIA");
        await CreatePlatformUnitAsync(op, center.CenterId, second, "CENTRO_DE_DIA");
        var admin = await StaffAsync(SystemProfile.Administracion, center.CenterId, center.AccountId, center.UnitId, first, second);
        var on = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, 0, true, true, true));
        Assert.True(on.Ok, on.Error?.Message);
        return (center, op, admin, first, second);
    }

    private static Task DeactivateAsync(SeededProfile admin, Guid unitId) =>
        new SqlCenterStructureRepository(TestDatabase.ConnectionFactory).ChangeUnitStatusAsync(AccessOf(admin), UnitId.From(unitId), active: false);

    /// <summary>La asistencia quedó apagada una sola vez, con su fila y su auditoría, firmadas por la Administración.</summary>
    private static async Task AssertTurnedOffOnceAsync(Guid centerId) => Assert.Equal("0|1|1", await ScalarAsync<string>("""
        SELECT CONCAT((SELECT TOP (1) CAST(activa AS INT) FROM dbo.asistencia_centro WHERE centro_id = @centerId ORDER BY numero DESC), '|',
                      (SELECT COUNT(*) FROM dbo.asistencia_centro WHERE centro_id = @centerId AND activa = 0 AND cambiado_por_perfil = N'ADMINISTRACION'), '|',
                      (SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @centerId AND accion_codigo = N'ATTENDANCE_CENTER_OFF'))
        """, new { centerId }));

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Las_dos_ultimas_unidades_de_dia_desactivadas_a_la_vez_apagan_la_asistencia_una_sola_vez()
    {
        var (center, _, admin, firstUnit, secondUnit) = await TwoDayUnitsAsync();
        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.centros WITH (UPDLOCK, ROWLOCK) WHERE id = @CenterId", new { center.CenterId }, holding);

        var one = Task.Run(() => DeactivateAsync(admin, firstUnit));
        var other = Task.Run(() => DeactivateAsync(admin, secondUnit));
        await AssertWaitsAsync(one, other);
        holding.Commit();

        await Task.WhenAll(one, other).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @CenterId AND tipo_de_servicio = N'CENTRO_DE_DIA' AND estado = 'ACTIVE'", new { center.CenterId }));
        await AssertTurnedOffOnceAsync(center.CenterId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Categoria", "Concurrencia")]
    public async Task Una_desactivacion_que_llega_mientras_se_corrige_un_tipo_decide_con_el_tipo_nuevo(bool sameUnit)
    {
        var (center, op, admin, firstUnit, secondUnit) = await TwoDayUnitsAsync();
        var target = sameUnit ? secondUnit : firstUnit;
        using var correcting = await OpenAsAsync(op);
        using var correction = correcting.BeginTransaction();
        await correcting.ExecuteAsync("dbo.corregir_tipo_unidad", new { centro_id = center.CenterId, unidad_id = secondUnit, tipo_codigo = "RESIDENCIA", cuenta_id = op.AccountId },
            correction, commandType: CommandType.StoredProcedure);

        var deactivation = Task.Run(() => DeactivateAsync(admin, target));
        await AssertWaitsAsync(deactivation);
        correction.Commit();

        await deactivation.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal("RESIDENCIA|INACTIVE", await ScalarAsync<string>("""
            SELECT CONCAT((SELECT tipo_de_servicio FROM dbo.unidades WHERE id = @secondUnit), '|', (SELECT estado FROM dbo.unidades WHERE id = @target))
            """, new { secondUnit, target }));
        if (sameUnit)
        {
            // Queda la otra unidad de día: la asistencia sigue encendida.
            Assert.Equal(1, await ScalarAsync<int>("SELECT TOP (1) CAST(activa AS INT) FROM dbo.asistencia_centro WHERE centro_id = @CenterId ORDER BY numero DESC", new { center.CenterId }));
        }
        else
        {
            // La corregida ya no es de día, así que la que se desactiva era la última.
            await AssertTurnedOffOnceAsync(center.CenterId);
        }
    }
}
