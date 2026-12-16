using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Domain.Platform;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using Day = ResidApp.IntegrationTests.TestSupport.DayCenterFixture.Day;

namespace ResidApp.IntegrationTests;

/// <summary>
/// El esquema de «Regreso a casa» del Centro de Día (script 0130, ADR 0021): cuatro tablas con sus reglas en la propia base de datos. Se prueban con SQL directo, como dueño de la base (los
/// disparadores y las restricciones rigen para cualquiera): solo en un Centro de Día, formas válidas e inválidas, versiones, tope de restricciones, nombres sin cifras ni signos, que nada se actualiza ni
/// se borra desde la aplicación y que el nombre de un tercero solo lo borra el procedimiento de supresión, solo la Administración de ese centro y sin dejar el nombre en la auditoría.
/// </summary>
public class RegresoEsquemaTests
{
    private static async Task<string?> TryAsync(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        try
        {
            await connection.ExecuteAsync(sql, parameters);
            return null;
        }
        catch (SqlException error)
        {
            return error.Message;
        }
    }

    private static Task<string?> SwitchAsync(Day d, string function, int number, bool on, bool informed = true, bool eipd = true, bool authority = false, bool staff = false) => TryAsync("""
        INSERT INTO dbo.regreso_funcion_centro (id, centro_id, funcion_codigo, numero, activa, confirma_informada, confirma_eipd, confirma_autoridad, confirma_personal, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
        VALUES (NEWID(), @CenterId, @function, @number, @on, @informed, @eipd, @authority, @staff, @AccountId, 'ADMINISTRACION', SYSUTCDATETIME())
        """, new { d.CenterId, d.AccountId, function, number, on, informed, eipd, authority, staff });

    private static Task<string?> HowAsync(Guid centerId, Guid residentId, Guid accountId, string medium, int number = 1, string profile = "ENFERMERIA") => TryAsync("""
        INSERT INTO dbo.regreso_como_vuelve (id, centro_id, residente_id, numero, medio_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
        VALUES (NEWID(), @centerId, @residentId, @number, @medium, @accountId, @profile, SYSUTCDATETIME())
        """, new { centerId, residentId, accountId, medium, number, profile });

    private static Task<string?> RestrictionAsync(Guid centerId, Guid residentId, Guid accountId, string type, Guid id, Guid reference, string profile = "ADMINISTRACION") => TryAsync("""
        INSERT INTO dbo.restriccion_entrega (id, centro_id, residente_id, tipo_codigo, restriccion_id, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
        VALUES (@id, @centerId, @residentId, @type, @reference, @accountId, @profile, SYSUTCDATETIME())
        """, new { centerId, residentId, accountId, type, id, reference, profile });

    private static Task<string?> NameAsync(Guid centerId, Guid residentId, Guid restriction, string name) => TryAsync("""
        INSERT INTO dbo.restriccion_entrega_nombre (restriccion_id, centro_id, residente_id, nombre) VALUES (@restriction, @centerId, @residentId, @name)
        """, new { centerId, residentId, restriction, name });

    /// <summary>Una ALTA con su nombre; devuelve el identificador de la restricción o el mensaje del primer error.</summary>
    private static async Task<(Guid Id, string? Error)> AddAsync(Day d, string name, string profile = "ADMINISTRACION", Guid? residentId = null)
    {
        var id = Guid.NewGuid();
        var resident = residentId ?? d.ResidentId;
        var error = await RestrictionAsync(d.CenterId, resident, d.AccountId, "ALTA", id, id, profile);
        return (id, error ?? await NameAsync(d.CenterId, resident, id, name));
    }

    [Theory]
    [InlineData("regreso_funcion_centro")]
    [InlineData("regreso_como_vuelve")]
    [InlineData("restriccion_entrega")]
    public async Task Una_residencia_no_admite_ninguna_fila_de_regreso_a_casa(string table)
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);
        var id = Guid.NewGuid();

        var message = table switch
        {
            "regreso_funcion_centro" => await SwitchAsync(d, "COMO_VUELVE", 1, on: true),
            "regreso_como_vuelve" => await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "FAMILIA"),
            _ => await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", id, id),
        };

        Assert.Contains("REGRESO_CENTER_INVALID", message ?? "sin error");
    }

    [Fact]
    public async Task Cada_funcion_tiene_su_interruptor_con_sus_confirmaciones_y_cada_fila_cambia_el_valor()
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);

        // Empieza apagado: la primera fila de una función es un encendido.
        Assert.Contains("REGRESO_SEQUENCE_INVALID", await SwitchAsync(d, "COMO_VUELVE", 1, on: false) ?? "");
        // Una función que no existe incumple también CK_rfc_confirmaciones, y cuál de las dos nombra SQL Server cambia de una base a otra.
        Assert.Matches("CK_rfc_(funcion|confirmaciones)", await SwitchAsync(d, "OTRA", 1, on: true) ?? "");
        // «Cómo vuelve»: dos confirmaciones, y las dos de los terceros no tienen sentido.
        Assert.Contains("CK_rfc_confirmaciones", await SwitchAsync(d, "COMO_VUELVE", 1, on: true, informed: false) ?? "");
        Assert.Contains("CK_rfc_confirmaciones", await SwitchAsync(d, "COMO_VUELVE", 1, on: true, eipd: false) ?? "");
        Assert.Contains("CK_rfc_confirmaciones", await SwitchAsync(d, "COMO_VUELVE", 1, on: true, authority: true) ?? "");
        Assert.Null(await SwitchAsync(d, "COMO_VUELVE", 1, on: true));
        Assert.Contains("REGRESO_SEQUENCE_INVALID", await SwitchAsync(d, "COMO_VUELVE", 2, on: true) ?? "");

        // La restricción tiene su propia numeración y pide las cuatro, aunque «Cómo vuelve» ya esté encendida.
        Assert.Contains("CK_rfc_confirmaciones", await SwitchAsync(d, "RESTRICCION_ENTREGA", 1, on: true) ?? "");
        Assert.Contains("CK_rfc_confirmaciones", await SwitchAsync(d, "RESTRICCION_ENTREGA", 1, on: true, authority: true) ?? "");
        Assert.Contains("CK_rfc_confirmaciones", await SwitchAsync(d, "RESTRICCION_ENTREGA", 1, on: true, authority: true, staff: true, eipd: false) ?? "");
        Assert.Null(await SwitchAsync(d, "RESTRICCION_ENTREGA", 1, on: true, authority: true, staff: true));

        // Apagar no pide ninguna confirmación y cada función se apaga sola.
        Assert.Null(await SwitchAsync(d, "RESTRICCION_ENTREGA", 2, on: false, informed: false, eipd: false));
        Assert.Contains("REGRESO_SEQUENCE_INVALID", await SwitchAsync(d, "RESTRICCION_ENTREGA", 3, on: false, informed: false, eipd: false) ?? "");
        Assert.Null(await SwitchAsync(d, "COMO_VUELVE", 2, on: false, informed: false, eipd: false));
    }

    [Fact]
    public async Task Encender_exige_una_unidad_de_dia_activa_y_dejar_el_centro_sin_ella_con_la_funcion_encendida_se_rechaza()
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        Assert.Null(await TryAsync("UPDATE dbo.unidades SET estado = 'INACTIVE' WHERE id = @UnitId", new { d.UnitId }));
        Assert.Contains("REGRESO_CENTER_INVALID", await SwitchAsync(d, "COMO_VUELVE", 1, on: true) ?? "");

        Assert.Null(await TryAsync("UPDATE dbo.unidades SET estado = 'ACTIVE' WHERE id = @UnitId", new { d.UnitId }));
        Assert.Null(await SwitchAsync(d, "RESTRICCION_ENTREGA", 1, on: true, authority: true, staff: true));
        Assert.Contains("REGRESO_NEEDS_DAY_UNIT", await TryAsync("UPDATE dbo.unidades SET estado = 'INACTIVE' WHERE id = @UnitId", new { d.UnitId }) ?? "sin error");

        // Apagada, la unidad se puede desactivar.
        Assert.Null(await SwitchAsync(d, "RESTRICCION_ENTREGA", 2, on: false, informed: false, eipd: false));
        Assert.Null(await TryAsync("UPDATE dbo.unidades SET estado = 'INACTIVE' WHERE id = @UnitId", new { d.UnitId }));
    }

    [Fact]
    public async Task Como_vuelve_tiene_cuatro_medios_sin_otro_lo_escriben_Administracion_y_Enfermeria_y_cada_version_es_distinta_de_la_anterior()
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);

        Assert.Contains("CK_rcv_medio", await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "OTRO") ?? "");
        Assert.Contains("CK_rcv_medio", await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "AMBULANCIA") ?? "");
        Assert.Contains("CK_rcv_perfil", await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "FAMILIA", profile: "AUXILIAR") ?? "");
        Assert.Contains("CK_rcv_perfil", await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "FAMILIA", profile: "MEDICINA") ?? "");
        Assert.Contains("REGRESO_SEQUENCE_INVALID", await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "FAMILIA", number: 2) ?? "");
        Assert.Null(await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "FAMILIA", profile: "ADMINISTRACION"));
        // La misma versión otra vez no es un cambio.
        Assert.Contains("REGRESO_SEQUENCE_INVALID", await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "FAMILIA", number: 2) ?? "");
        Assert.Contains("UX_rcv_numero", await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "EMPRESA", number: 1) ?? "");
        Assert.Null(await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "SOLO", number: 2));
        Assert.Null(await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "TRANSPORTE_CENTRO", number: 3));
    }

    [Fact]
    public async Task Solo_se_escribe_para_una_persona_que_esta_ahora_en_una_unidad_de_Centro_de_Dia_activa_y_no_suspendida()
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var residenceUnit = await DayCenterFixture.AddOtherServiceWithUnitAsync(d.CenterId, CenterServiceType.Residencia);
        var inResidence = await DayCenterFixture.AddResidentAsync(d.AccountId, d.CenterId, residenceUnit, "Persona de la residencia (ficticia)");

        Assert.Contains("REGRESO_NOT_IN_DAY_UNIT", await HowAsync(d.CenterId, inResidence, d.AccountId, "FAMILIA") ?? "sin error");
        var id = Guid.NewGuid();
        Assert.Contains("REGRESO_NOT_IN_DAY_UNIT", await RestrictionAsync(d.CenterId, inResidence, d.AccountId, "ALTA", id, id) ?? "sin error");

        Assert.Null(await TryAsync("""
            INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en)
            VALUES (NEWID(), @ResidentId, @CenterId, @UnitId, @AccountId, SYSUTCDATETIME())
            """, new { d.ResidentId, d.CenterId, d.UnitId, d.AccountId }));
        Assert.Contains("REGRESO_RESIDENT_INVALID", await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "FAMILIA") ?? "sin error");
        var other = Guid.NewGuid();
        Assert.Contains("REGRESO_RESIDENT_INVALID", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", other, other) ?? "sin error");
    }

    [Fact]
    public async Task La_restriccion_tiene_ALTA_y_BAJA_con_sus_perfiles_una_BAJA_por_ALTA_y_hasta_cinco_vigentes()
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var first = Guid.NewGuid();

        // Forma: la ALTA es su propia referencia y la anotan Administración o Enfermería; la BAJA remite a una ALTA y solo la hace Administración.
        Assert.Contains("CK_rre_forma", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", first, Guid.NewGuid()) ?? "");
        Assert.Contains("CK_rre_forma", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", first, first, profile: "AUXILIAR") ?? "");
        Assert.Contains("CK_rre_forma", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", first, first, profile: "MEDICINA") ?? "");
        Assert.Contains("CK_rre_tipo", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "OTRA", first, first) ?? "");
        Assert.Null(await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", first, first, profile: "ENFERMERIA"));

        var second = Guid.NewGuid();
        Assert.Null(await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", second, second, profile: "ADMINISTRACION"));

        // La BAJA: solo Administración, remite a una ALTA de la misma persona y centro, y una sola vez.
        var baja = Guid.NewGuid();
        Assert.Contains("CK_rre_forma", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "BAJA", baja, first, profile: "ENFERMERIA") ?? "");
        Assert.Contains("CK_rre_forma", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "BAJA", baja, baja) ?? "");
        // Una referencia que no existe la rechaza antes la clave foránea.
        Assert.Contains("FK_rre_restriccion", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "BAJA", baja, Guid.NewGuid()) ?? "sin error");
        var neighbour = await DayCenterFixture.AddResidentAsync(d.AccountId, d.CenterId, d.UnitId, "Otra persona (ficticia)");
        Assert.Contains("REGRESO_RESTRICTION_INVALID", await RestrictionAsync(d.CenterId, neighbour, d.AccountId, "BAJA", baja, first) ?? "sin error");
        var elsewhere = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        Assert.Contains("REGRESO_RESTRICTION_INVALID", await RestrictionAsync(elsewhere.CenterId, elsewhere.ResidentId, elsewhere.AccountId, "BAJA", baja, first) ?? "sin error");
        Assert.Null(await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "BAJA", baja, first));
        Assert.Contains("UX_rre_baja", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "BAJA", Guid.NewGuid(), first) ?? "");
        // Una BAJA no se retira con otra BAJA.
        Assert.Contains("REGRESO_RESTRICTION_INVALID", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "BAJA", Guid.NewGuid(), baja) ?? "sin error");

        // Tope: con la segunda vigente y cuatro más son cinco; una sexta se rechaza y retirar una deja sitio.
        for (var i = 0; i < 4; i++)
        {
            var id = Guid.NewGuid();
            Assert.Null(await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", id, id));
        }

        var sixth = Guid.NewGuid();
        Assert.Contains("REGRESO_RESTRICTION_LIMIT", await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", sixth, sixth) ?? "sin error");
        Assert.Null(await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "BAJA", Guid.NewGuid(), second));
        Assert.Null(await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", sixth, sixth));
        // El tope es por persona.
        var otherId = Guid.NewGuid();
        Assert.Null(await RestrictionAsync(d.CenterId, neighbour, d.AccountId, "ALTA", otherId, otherId));
    }

    [Theory]
    [InlineData("Ana")]
    [InlineData("María-José Núñez i Vall·llosera")]
    [InlineData("Seán O'Brien")]
    [InlineData("Marco D’Alessandro")]
    [InlineData("Josep M. Çabrera")]
    [InlineData("Zoë Müller-Łukasik")]
    public async Task El_nombre_admite_letras_con_acentos_espacio_guion_apostrofo_y_punto(string name)
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        Assert.Null((await AddAsync(d, name)).Error);
    }

    [Theory]
    [InlineData("A")]
    [InlineData(" Ana")]
    [InlineData("Ana ")]
    [InlineData("Juan 12345678A")]
    [InlineData("612345678")]
    [InlineData("Juan (hermano)")]
    [InlineData("Juan, orden de alejamiento")]
    [InlineData("Juan: no")]
    [InlineData("Juan\nPérez")]
    [InlineData("Juan_Pérez")]
    [InlineData("Juan@correo")]
    [InlineData("Juan × Ana")]
    [InlineData("Juan ÷ Ana")]
    public async Task El_nombre_no_admite_cifras_ni_signos_ni_saltos_ni_espacios_en_los_extremos(string name)
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        Assert.Contains("CK_rrn_nombre", (await AddAsync(d, name)).Error ?? "sin error");
    }

    [Fact]
    public async Task El_nombre_tiene_60_caracteres_como_maximo()
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        Assert.NotNull((await AddAsync(d, new string('a', 61))).Error);
        Assert.Null((await AddAsync(d, new string('a', 60))).Error);
    }

    [Fact]
    public async Task El_nombre_remite_a_una_ALTA_de_esa_persona_y_no_repite_el_de_otra_vigente_sin_distinguir_mayusculas_ni_acentos()
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var neighbour = await DayCenterFixture.AddResidentAsync(d.AccountId, d.CenterId, d.UnitId, "Otra persona (ficticia)");

        var first = await AddAsync(d, "María Núñez");
        Assert.Null(first.Error);
        // Un nombre por fila estructural.
        Assert.Contains("PK_rrn", await NameAsync(d.CenterId, d.ResidentId, first.Id, "Otro nombre") ?? "");
        // Sin ALTA, o con la ALTA de otra persona, no hay nombre.
        Assert.Contains("FK_rrn_restriccion", await NameAsync(d.CenterId, d.ResidentId, Guid.NewGuid(), "Pedro Gil") ?? "sin error");
        var forNeighbour = Guid.NewGuid();
        Assert.Null(await RestrictionAsync(d.CenterId, neighbour, d.AccountId, "ALTA", forNeighbour, forNeighbour));
        Assert.Contains("REGRESO_RESTRICTION_INVALID", await NameAsync(d.CenterId, d.ResidentId, forNeighbour, "Pedro Gil") ?? "sin error");
        // Una BAJA no lleva nombre.
        var baja = Guid.NewGuid();
        Assert.Null(await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "BAJA", baja, first.Id));
        Assert.Contains("REGRESO_RESTRICTION_INVALID", await NameAsync(d.CenterId, d.ResidentId, baja, "Pedro Gil") ?? "sin error");

        // Con la primera retirada, el mismo nombre se puede volver a anotar; con una vigente, no (aunque cambien mayúsculas y acentos).
        var again = await AddAsync(d, "MARIA NUNEZ");
        Assert.Null(again.Error);
        var duplicate = await AddAsync(d, "maría núñez");
        Assert.Contains("REGRESO_NAME_DUPLICATE", duplicate.Error ?? "sin error");
        // En otra persona el mismo nombre es válido: la regla es por persona.
        Assert.Null((await AddAsync(d, "maría núñez", residentId: neighbour)).Error);
    }

    [Theory]
    [InlineData("regreso_funcion_centro")]
    [InlineData("regreso_como_vuelve")]
    [InlineData("restriccion_entrega")]
    public async Task Las_tablas_de_solo_anadir_rechazan_actualizar_y_borrar(string table)
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var id = Guid.NewGuid();
        Assert.Null(table switch
        {
            "regreso_funcion_centro" => await SwitchAsync(d, "COMO_VUELVE", 1, on: true),
            "regreso_como_vuelve" => await HowAsync(d.CenterId, d.ResidentId, d.AccountId, "FAMILIA"),
            _ => await RestrictionAsync(d.CenterId, d.ResidentId, d.AccountId, "ALTA", id, id),
        });

        Assert.Contains("REGRESO_IMMUTABLE", await TryAsync($"UPDATE dbo.{table} SET centro_id = centro_id WHERE centro_id = @CenterId", new { d.CenterId }) ?? "sin error");
        Assert.Contains("REGRESO_IMMUTABLE", await TryAsync($"DELETE FROM dbo.{table} WHERE centro_id = @CenterId", new { d.CenterId }) ?? "sin error");
    }

    [Fact]
    public async Task El_nombre_no_se_actualiza_nunca()
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        Assert.Null((await AddAsync(d, "Pedro Gil")).Error);

        Assert.Contains("REGRESO_IMMUTABLE", await TryAsync("UPDATE dbo.restriccion_entrega_nombre SET nombre = N'Otro Nombre' WHERE centro_id = @CenterId", new { d.CenterId }) ?? "sin error");
    }

    [Fact]
    public async Task Solo_el_procedimiento_de_supresion_borra_el_nombre_lo_hace_la_Administracion_de_ese_centro_y_no_deja_el_nombre_en_la_auditoria()
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var entry = await AddAsync(d, "Pedro Gil Ramos");
        Assert.Null(entry.Error);
        var neighbourEntry = await AddAsync(d, "Luis Pérez");
        Assert.Null(neighbourEntry.Error);

        var (admin, adminAccount) = await OpenAsAsync(d, "ADMINISTRACION");
        using (admin)
        {
            // Una restricción que no existe.
            Assert.Contains("REGRESO_RESTRICTION_INVALID", await ExecuteAsync(admin, d.CenterId, adminAccount, Guid.NewGuid()) ?? "sin error");
            Assert.Null(await ExecuteAsync(admin, d.CenterId, adminAccount, entry.Id));
            // Una vez suprimido, no queda nada que suprimir.
            Assert.Contains("REGRESO_RESTRICTION_INVALID", await ExecuteAsync(admin, d.CenterId, adminAccount, entry.Id) ?? "sin error");
        }

        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(0, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.restriccion_entrega_nombre WHERE restriccion_id = @Id", new { entry.Id }));
        // La fila estructural queda: «nombre suprimido»; la otra entrada no se toca.
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.restriccion_entrega WHERE id = @Id AND tipo_codigo = 'ALTA'", new { entry.Id }));
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.restriccion_entrega_nombre WHERE restriccion_id = @Id", new { Id = neighbourEntry.Id }));
        // La auditoría solo lleva identificadores.
        var audit = await db.QuerySingleAsync<(string Action, string Resource, Guid RecordId, Guid? ResidentId, string? Justification)>(
            "SELECT accion_codigo, tipo_recurso, recurso_id, residente_id, justificacion FROM dbo.eventos_auditoria WHERE recurso_id = @Id", new { entry.Id });
        Assert.Equal(("DELIVERY_RESTRICTION_ERASE", "DELIVERY_RESTRICTION", entry.Id, (Guid?)d.ResidentId, (string?)null), audit);
    }

    [Theory]
    [InlineData("ENFERMERIA")]
    [InlineData("AUXILIAR")]
    [InlineData("PLATAFORMA")]
    public async Task Otro_perfil_no_puede_suprimir_un_nombre(string profile)
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var entry = await AddAsync(d, "Pedro Gil Ramos");
        Assert.Null(entry.Error);

        var (other, otherAccount) = await OpenAsAsync(d, profile);
        using var connection = other;
        Assert.Contains("REGRESO_ERASE_FORBIDDEN", await ExecuteAsync(connection, d.CenterId, otherAccount, entry.Id) ?? "sin error");
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.restriccion_entrega_nombre WHERE restriccion_id = @Id", new { entry.Id }));
    }

    [Fact]
    public async Task La_Administracion_de_otro_centro_no_puede_suprimir_un_nombre_ni_con_la_cuenta_de_otra_persona()
    {
        var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var elsewhere = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var entry = await AddAsync(d, "Pedro Gil Ramos");
        Assert.Null(entry.Error);

        var (foreign, foreignAccount) = await OpenAsAsync(elsewhere, "ADMINISTRACION");
        using var connection = foreign;
        // Pide suprimir en un centro que no es el suyo.
        Assert.Contains("REGRESO_ERASE_FORBIDDEN", await ExecuteAsync(connection, d.CenterId, foreignAccount, entry.Id) ?? "sin error");
        // En su propio centro, la restricción de otro centro no existe para ella (seguridad por filas).
        Assert.Contains("REGRESO_RESTRICTION_INVALID", await ExecuteAsync(connection, elsewhere.CenterId, foreignAccount, entry.Id) ?? "sin error");
        // La cuenta de la Administración de un centro no vale con la sesión de otra persona.
        Assert.Contains("REGRESO_ERASE_FORBIDDEN", await ExecuteAsync(connection, d.CenterId, d.AccountId, entry.Id) ?? "sin error");
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.restriccion_entrega_nombre WHERE restriccion_id = @Id", new { entry.Id }));
    }

    private static async Task<string?> ExecuteAsync(SqlConnection connection, Guid centerId, Guid accountId, Guid restriction)
    {
        try
        {
            await connection.ExecuteAsync("EXEC dbo.suprimir_nombre_restriccion @CenterId, @restriction, @AccountId", new { CenterId = centerId, restriction, AccountId = accountId });
            return null;
        }
        catch (SqlException error)
        {
            return error.Message;
        }
    }

    private sealed class FixedTenant(TenantScope scope) : ITenantContext
    {
        public Task<TenantScope?> GetAsync(CancellationToken ct = default) => Task.FromResult<TenantScope?>(scope);
    }

    /// <summary>Una conexión con la sesión de SQL de la persona que lleva ese perfil en ese centro (la cuenta de la Administración del centro; para los demás perfiles, una cuenta nueva con ese perfil).</summary>
    private static async Task<(SqlConnection Connection, Guid AccountId)> OpenAsAsync(Day center, string profile)
    {
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        if (profile == "ADMINISTRACION")
        {
            var scope = await db.QuerySingleAsync<(Guid Id, string Subject)>("""
                SELECT ambito.id, cuenta.sujeto_externo FROM dbo.ambitos_perfil ambito JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
                 WHERE ambito.cuenta_id = @AccountId AND ambito.perfil_codigo = 'ADMINISTRACION'
                """, new { center.AccountId });
            return (await new SqlConnectionFactory(TestDatabase.ConnectionString, new FixedTenant(new TenantScope(scope.Subject, scope.Id))).OpenAsync(), center.AccountId);
        }

        var accountId = Guid.NewGuid();
        var scopeId = Guid.NewGuid();
        var subject = $"test-reg-{Guid.NewGuid():N}"[..28];
        var centerId = profile == "PLATAFORMA" ? PlatformCenter.Id : center.CenterId;
        await db.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en) VALUES (@accountId, @subject, N'Persona de prueba', 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@scopeId, @accountId, @centerId, @profile, 'ACTIVE', SYSUTCDATETIME(), @accountId)
            """, new { accountId, subject, scopeId, centerId, profile });
        return (await new SqlConnectionFactory(TestDatabase.ConnectionString, new FixedTenant(new TenantScope(subject, scopeId))).OpenAsync(), accountId);
    }
}
