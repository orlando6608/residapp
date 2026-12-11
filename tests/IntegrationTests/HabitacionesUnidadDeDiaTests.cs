using Dapper;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Domain.Structure;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.AdministracionResidentesTests;

namespace ResidApp.IntegrationTests;

/// <summary>ADR 0020, punto 22: una habitación solo existe en una unidad de Residencia. La comprobación está en el repositorio, dentro de la transacción,
/// así que vale para la pantalla, para la importación y para cualquier otro camino. Cada prueba crea su propio centro, con los dos servicios.</summary>
public class HabitacionesUnidadDeDiaTests
{
    internal static async Task<(SeededProfile Admin, UnitId DayUnit)> MixedCenterAsync()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var dayUnit = UnitId.From(await DayCenterFixture.AddOtherServiceWithUnitAsync(admin.CenterId.Value, CenterServiceType.CentroDeDia));
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @ProfileScopeId, @CenterId, @UnitId, SYSUTCDATETIME(), @AccountId)
            """, new { admin.ProfileScopeId, CenterId = admin.CenterId.Value, UnitId = dayUnit.Value, AccountId = admin.AccountId.Value });
        return (admin, dayUnit);
    }

    private static async Task<int> RoomCountAsync(UnitId unit)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.habitaciones WHERE unidad_id = @Unit", new { Unit = unit.Value });
    }

    [Fact]
    public async Task CrearHabitacion_EnUnaUnidadDeCentroDeDia_SeRechazaYNoCreaNada_YEnLaDeResidenciaSiSePuede()
    {
        var (admin, dayUnit) = await MixedCenterAsync();
        var estructura = BuildEstructura(admin.ExternalSubject);

        var inDay = await estructura.CreateRoomAsync(new CreateRoomCommand(admin.ProfileScopeId, admin.CenterId, Guid.NewGuid(), dayUnit, "Habitación 1"));
        var inResidence = await estructura.CreateRoomAsync(new CreateRoomCommand(admin.ProfileScopeId, admin.CenterId, Guid.NewGuid(), admin.UnitId, "Habitación 1"));

        Assert.False(inDay.Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, inDay.Error!.Code);
        Assert.Equal(CenterLayout.RoomUnitNotResidenceText, inDay.Error.Message);
        Assert.Equal(0, await RoomCountAsync(dayUnit));
        Assert.True(inResidence.Ok, inResidence.Error?.Message);
        Assert.Equal(1, await RoomCountAsync(admin.UnitId));
    }

    [Fact]
    public async Task UnaHabitacionActivaAntiguaEnUnaUnidadDeCentroDeDia_NiSeOfreceNiObligaAElegirCama_YEnLaDeResidenciaSi()
    {
        // Orlando, 2026-12-10: solo puede venir de antes de cerrar el hueco, y desde la aplicación no se puede desactivar. Se ignora al leer.
        var (admin, dayUnit) = await MixedCenterAsync();
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            foreach (var unit in new[] { dayUnit.Value, admin.UnitId.Value })
            {
                await connection.ExecuteAsync("""
                    DECLARE @room UNIQUEIDENTIFIER = NEWID();
                    INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                    VALUES (@room, @CenterId, @unit, N'Habitación sembrada', 'ACTIVE', SYSUTCDATETIME(), @AccountId);
                    INSERT INTO dbo.plazas (id, centro_id, unidad_id, habitacion_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                    VALUES (NEWID(), @CenterId, @unit, @room, N'Cama sembrada', 'ACTIVE', SYSUTCDATETIME(), @AccountId)
                    """, new { CenterId = admin.CenterId.Value, unit, AccountId = admin.AccountId.Value });
            }
        }

        var offered = await new SqlLocationOptionsDirectory(TestDatabase.ConnectionFactory).ListAsync(admin.ExternalSubject, admin.ProfileScopeId, admin.CenterId);

        Assert.NotEmpty(offered);
        Assert.All(offered, option => Assert.Equal(admin.UnitId, option.UnitId));
        // Sin cama elegida y sin «Pendiente de asignar»: en la unidad de día el alta entra; en la de Residencia, que tiene una libre, no.
        Assert.NotEqual(Guid.Empty, (await CreateResidentAsync(admin, "Alta en la unidad de día (ficticia)", dayUnit)).Value);
        var rejected = await Assert.ThrowsAsync<DomainValidationException>(() => CreateResidentAsync(admin, "Alta sin cama (ficticia)", admin.UnitId));
        Assert.Equal("PLACE_REQUIRED", rejected.Code);
    }

    /// <summary>Las pantallas no la ofrecen; esto es un envío preparado a mano con una habitación o cama antigua (ADR 0020, punto 22).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ElAltaElReingresoYElTraslado_NoGuardanUnaHabitacionNiUnaCamaDeUnaUnidadDeCentroDeDia(bool conCama)
    {
        var (admin, dayUnit) = await MixedCenterAsync();
        var roomId = Guid.NewGuid();
        var placeId = Guid.NewGuid();
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                VALUES (@roomId, @CenterId, @UnitId, N'Habitación sembrada', 'ACTIVE', SYSUTCDATETIME(), @AccountId);
                INSERT INTO dbo.plazas (id, centro_id, unidad_id, habitacion_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                VALUES (@placeId, @CenterId, @UnitId, @roomId, N'Cama sembrada', 'ACTIVE', SYSUTCDATETIME(), @AccountId)
                """, new { roomId, placeId, CenterId = admin.CenterId.Value, UnitId = dayUnit.Value, AccountId = admin.AccountId.Value });
        }

        Guid? room = conCama ? null : roomId;
        Guid? place = conCama ? placeId : null;

        var admission = await Assert.ThrowsAsync<DomainValidationException>(() => new SqlResidentRepository(TestDatabase.ConnectionFactory).CreateWithInitialLocationAsync(new CreateResidentInput(
            admin.AccountId, SystemProfile.Administracion, admin.CenterId, dayUnit, "Alta con habitación (ficticia)", new DateOnly(1940, 5, 20),
            DocumentedSexCode.NoConsta, null, null, null, room, place, Guid.NewGuid())));
        Assert.Equal(CenterLayout.RoomUnitNotResidenceCode, admission.Code);

        var resident = await CreateResidentAsync(admin, "Residente que vuelve (ficticio)");
        var transfers = new ResidentTransferApplicationService(
            new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new FixedDayRoomSessionIdentityProvider(admin.ExternalSubject),
            new SqlResidentTransferRepository(TestDatabase.ConnectionFactory));
        TransferResidentCommand Transfer(Guid? withRoom, Guid? withPlace) =>
            new(admin.ProfileScopeId, admin.CenterId, resident, admin.UnitId, dayUnit, withRoom, withPlace, Guid.NewGuid());

        var transfer = await transfers.TransferAsync(Transfer(room, place));
        Assert.False(transfer.Ok);
        Assert.Equal(CenterLayout.RoomUnitNotResidenceText, transfer.Error!.Message);

        var statuses = EstadoResidenteTests.Build(admin.ExternalSubject);
        var discharged = await statuses.DischargeAsync(new DischargeResidentCommand(
            admin.ProfileScopeId, admin.CenterId, resident, Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, null));
        Assert.True(discharged.Ok, discharged.Error?.Message);
        ReactivateResidentCommand Reactivate(Guid? withRoom, Guid? withPlace) =>
            new(admin.ProfileScopeId, admin.CenterId, resident, Guid.NewGuid(), dayUnit, withRoom, withPlace);

        var reactivation = await statuses.ReactivateAsync(Reactivate(room, place));
        Assert.False(reactivation.Ok);
        Assert.Equal(CenterLayout.RoomUnitNotResidenceText, reactivation.Error!.Message);

        using (var check = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            Assert.Equal(0, await check.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.intervalos_ubicacion_residente WHERE centro_id = @CenterId AND unidad_id = @UnitId",
                new { CenterId = admin.CenterId.Value, UnitId = dayUnit.Value }));
        }

        // Los mismos envíos sin habitación ni cama sí entran.
        var back = await statuses.ReactivateAsync(Reactivate(null, null));
        Assert.True(back.Ok, back.Error?.Message);
    }

    private sealed class FixedDayRoomSessionIdentityProvider(string externalSubject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
            Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
    }

    [Fact]
    public async Task ReactivarUnaHabitacionAntiguaEnUnaUnidadDeCentroDeDia_SeRechaza()
    {
        var (admin, dayUnit) = await MixedCenterAsync();
        var roomId = Guid.NewGuid();
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            // Una habitación inactiva que quedó de cuando la unidad era de Residencia (el cambio de tipo exige que no haya activas).
            await connection.ExecuteAsync("""
                INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                VALUES (@Id, @CenterId, @UnitId, N'Antigua', 'INACTIVE', SYSUTCDATETIME(), @AccountId)
                """, new { Id = roomId, CenterId = admin.CenterId.Value, UnitId = dayUnit.Value, AccountId = admin.AccountId.Value });
        }

        var result = await BuildEstructura(admin.ExternalSubject).ChangeRoomStatusAsync(new ChangeRoomStatusCommand(admin.ProfileScopeId, admin.CenterId, roomId, true));

        Assert.False(result.Ok);
        Assert.Equal(CenterLayout.RoomUnitNotResidenceText, result.Error!.Message);
        using var check = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal("INACTIVE", await check.ExecuteScalarAsync<string>("SELECT estado FROM dbo.habitaciones WHERE id = @Id", new { Id = roomId }));
    }
}
