using Dapper;

namespace ResidApp.FunctionalTests;

public partial class ServiciosYUnidadesPaginasTests
{
    [Fact]
    public async Task Un_alta_de_unidad_preparada_antes_del_segundo_servicio_dice_que_la_crea_Plataforma()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var admin = await LoginAsync($"b2-admin-{suffix}");

        var result = await PostAsync(admin, "/Administracion/Estructura", "/Administracion/NuevaUnidad",
            [new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.Nombre", "Unidad Tarde (ficticia)")]);

        Assert.Contains("una unidad nueva la crea Plataforma", result);
        Assert.DoesNotContain("Ya existe una unidad con ese nombre", result);
    }

    [Fact]
    public async Task Reactivar_una_unidad_de_un_servicio_dado_de_baja_dice_por_que_no_se_puede()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        var admin = await LoginAsync($"b2-admin-{suffix}");
        Guid unit;
        using (var connection = await Db.OpenAsync())
        {
            unit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId", new { centerId });
        }

        List<KeyValuePair<string, string>> State(bool active) => [new("unidadId", unit.ToString()), new("activa", active ? "true" : "false"), new("confirmada", "true")];
        await PostAsync(admin, "/Administracion/Estructura", "/Administracion/EstadoUnidad", State(false));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/QuitarServicio", ServiceFields(centerId, "CentroDeDia"));

        var screen = await GetAsync(admin, "/Administracion/Estructura");
        Assert.Contains(">Reactivar</button>", System.Text.RegularExpressions.Regex.Replace(screen, @"\s+(?=</button>)|(?<=>)\s+", ""));
        var result = await PostAsync(admin, "/Administracion/Estructura", "/Administracion/EstadoUnidad", State(true));

        Assert.Contains("El centro ya no ofrece el servicio de esta unidad: no se puede reactivar.", result);
    }
}
