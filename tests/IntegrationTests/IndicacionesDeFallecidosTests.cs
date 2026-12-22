using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Domain.Residents;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.EnfermeriaApplicationServiceTests;

namespace ResidApp.IntegrationTests;

/// <summary>
/// La baja por fallecimiento cierra los episodios y deja las indicaciones como estaban (script 0042), pero salen de las listas de Enfermería y
/// Medicina y quedan solo dentro del episodio (CJ, 2026-12-17). Si el residente se reactiva, vuelven.
/// </summary>
public class IndicacionesDeFallecidosTests
{
    private sealed record Seed(SeededProfile Nurse, SeededProfile Doctor, SeededProfile Admin, ResidentId Resident, Guid EventId);

    private static async Task<Seed> SeedWithIndicationAsync()
    {
        var (nurse, _, eventId) = await SeedOwnEventAsync();
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId);
        await IndicateAsync(nurse, doctor, eventId);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, nurse.CenterId, nurse.UnitId);
        return new Seed(nurse, doctor, admin, (await DetailAsync(nurse, eventId)).ResidentId, eventId);
    }

    private static async Task IndicateAsync(SeededProfile nurse, SeededProfile doctor, Guid eventId)
    {
        var assessed = await StartAndSaveAsync(nurse, eventId);
        Assert.True((await BuildService(nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(nurse, eventId, assessed))).Ok);
        var revision = await MedicinaApplicationServiceTests.StartAndSaveMedicalAsync(doctor, eventId);
        Assert.True((await MedicinaApplicationServiceTests.BuildMedicina(doctor.ExternalSubject)
            .RegisterMedicalIndicationAsync(MedicinaApplicationServiceTests.Indication(doctor, eventId, revision))).Ok);
    }

    private static async Task<MedicalIndicationListItem> NursingItemAsync(Seed seed) => Assert.Single(await NursingListAsync(seed));

    private static async Task<MedicalIndicationListItem> MedicineItemAsync(Seed seed) => Assert.Single(await MedicineListAsync(seed));

    private static async Task<IReadOnlyList<MedicalIndicationListItem>> NursingListAsync(Seed seed)
    {
        var pending = await BuildService(seed.Nurse.ExternalSubject)
            .ListPendingIndicationsAsync(new ListPendingIndicationsCommand(seed.Nurse.ProfileScopeId, seed.Nurse.CenterId));
        Assert.True(pending.Ok, pending.Error?.Message);
        return pending.Value!;
    }

    private static async Task<IReadOnlyList<MedicalIndicationListItem>> MedicineListAsync(Seed seed)
    {
        var listed = await MedicinaApplicationServiceTests.BuildMedicina(seed.Doctor.ExternalSubject)
            .ListMedicalIndicationsAsync(new ListMedicalIndicationsCommand(seed.Doctor.ProfileScopeId, seed.Doctor.CenterId));
        Assert.True(listed.Ok, listed.Error?.Message);
        return listed.Value!;
    }

    private static async Task DischargeByDeathAsync(Seed seed)
    {
        var died = await EstadoResidenteTests.Build(seed.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), ResidentDischargeReason.Fallecimiento, null));
        Assert.True(died.Ok, died.Error?.Message);
    }

    [Fact]
    public async Task Las_indicaciones_sin_cumplir_de_un_fallecido_salen_de_las_listas_y_quedan_en_el_episodio()
    {
        var seed = await SeedWithIndicationAsync();
        await NursingItemAsync(seed);
        await MedicineItemAsync(seed);
        Assert.False((await DetailAsync(seed.Nurse, seed.EventId)).ResidentDeceased);

        await DischargeByDeathAsync(seed);

        Assert.Empty(await NursingListAsync(seed));
        Assert.Empty(await MedicineListAsync(seed));
        var detail = await DetailAsync(seed.Nurse, seed.EventId);
        Assert.True(detail.ResidentDeceased);
        Assert.Equal(MedicalIndicationStatus.PendienteLectura, Assert.Single(detail.Medical.Indications).Status);
    }

    [Fact]
    public async Task La_baja_de_un_fallecido_no_saca_de_las_listas_las_indicaciones_de_otro_residente()
    {
        var seed = await SeedWithIndicationAsync();
        var other = await AdministracionResidentesTests.CreateResidentAsync(seed.Admin, "Residente Otra Indicación");
        var otherEvent = (await BuildService(seed.Nurse.ExternalSubject).RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            seed.Nurse.ProfileScopeId, seed.Nurse.CenterId, other, "Tos desde la mañana.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()))).Value!.EventId;
        await IndicateAsync(seed.Nurse, seed.Doctor, otherEvent);
        Assert.Equal(2, (await NursingListAsync(seed)).Count);
        Assert.Equal(2, (await MedicineListAsync(seed)).Count);

        await DischargeByDeathAsync(seed);

        Assert.Equal(otherEvent, (await NursingItemAsync(seed)).EventId);
        Assert.Equal(otherEvent, (await MedicineItemAsync(seed)).EventId);
    }

    [Fact]
    public async Task Las_de_una_baja_por_otro_motivo_siguen_en_las_listas()
    {
        var seed = await SeedWithIndicationAsync();
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await BajaAnteriorAlBloqueo.RegistrarAsync(connection, seed.Resident.Value, seed.Admin.AccountId.Value);
        }

        await NursingItemAsync(seed);
        await MedicineItemAsync(seed);
        Assert.False((await DetailAsync(seed.Nurse, seed.EventId)).ResidentDeceased);
    }

    [Theory]
    // Ninguna pantalla lo ofrece ya, pero una lista abierta desde antes de la baja todavía lo guarda. La no realizada tampoco vuelve a la lista de Medicina.
    [InlineData(true)]
    [InlineData(false)]
    public async Task Una_indicacion_de_un_fallecido_se_puede_leer_y_registrar_y_el_episodio_sigue_cerrado(bool done)
    {
        var seed = await SeedWithIndicationAsync();
        await DischargeByDeathAsync(seed);
        var service = BuildService(seed.Nurse.ExternalSubject);
        async Task RecordAsync(bool? outcome, string? incident)
        {
            var indication = Assert.Single((await DetailAsync(seed.Nurse, seed.EventId)).Medical.Indications);
            var recorded = await service.RecordIndicationProgressAsync(new RecordIndicationProgressCommand(
                seed.Nurse.ProfileScopeId, seed.Nurse.CenterId, seed.EventId, indication.Id, indication.Revision, outcome, incident));
            Assert.True(recorded.Ok, recorded.Error?.Message);
        }

        await RecordAsync(null, null);
        Assert.Equal(MedicalIndicationStatus.Leida, Assert.Single((await DetailAsync(seed.Nurse, seed.EventId)).Medical.Indications).Status);
        await RecordAsync(done, done ? null : "El residente falleció antes de poder hacerla.");

        var detail = await DetailAsync(seed.Nurse, seed.EventId);
        Assert.Equal(done ? MedicalIndicationStatus.Realizada : MedicalIndicationStatus.NoRealizada, Assert.Single(detail.Medical.Indications).Status);
        Assert.Equal(ClinicalEventStatus.Cerrado, detail.Status);
        Assert.Empty(await MedicineListAsync(seed));
    }

    [Fact]
    public async Task Las_de_un_suspendido_salen_de_las_listas_con_su_episodio_y_al_reanudar_no_vuelven()
    {
        // Salen como las de un fallecido (CJ, 2026-12-17), porque la suspensión cierra el episodio (script 0142); al reanudar sigue cerrado y no vuelven.
        var seed = await SeedWithIndicationAsync();
        Assert.False((await NursingItemAsync(seed)).ResidentSuspended);
        await MedicineItemAsync(seed);
        var status = EstadoResidenteTests.Build(seed.Admin.ExternalSubject);

        Assert.Equal(1, (await status.SuspendAsync(new SuspendResidentCommand(seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), null))).Value);
        Assert.Empty(await NursingListAsync(seed));
        Assert.Empty(await MedicineListAsync(seed));

        Assert.True((await status.ResumeAsync(seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident)).Ok);
        Assert.Empty(await NursingListAsync(seed));
        Assert.Empty(await MedicineListAsync(seed));
        Assert.Equal(ClinicalEventStatus.Cerrado, (await DetailAsync(seed.Nurse, seed.EventId)).Status);
    }

    [Fact]
    public async Task Si_el_fallecimiento_se_registro_por_error_al_reactivar_vuelven_a_las_listas()
    {
        var seed = await SeedWithIndicationAsync();
        await DischargeByDeathAsync(seed);
        Assert.Empty(await NursingListAsync(seed));

        var reactivated = await EstadoResidenteTests.Build(seed.Admin.ExternalSubject).ReactivateAsync(new ReactivateResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), seed.Admin.UnitId, null, null));
        Assert.True(reactivated.Ok, reactivated.Error?.Message);

        Assert.Equal(MedicalIndicationStatus.PendienteLectura, (await NursingItemAsync(seed)).Indication.Status);
        await MedicineItemAsync(seed);
        Assert.False((await DetailAsync(seed.Nurse, seed.EventId)).ResidentDeceased);
    }
}
