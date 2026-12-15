using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Domain.Residents;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.EnfermeriaApplicationServiceTests;

namespace ResidApp.IntegrationTests;

/// <summary>
/// La baja por fallecimiento cierra los episodios y deja las indicaciones como estaban (script 0042). Las que quedaron sin cumplir siguen en las
/// listas de Enfermería y Medicina, como piden los flujos («visibles hasta su resolución»), marcadas como de un residente fallecido.
/// </summary>
public class IndicacionesDeFallecidosTests
{
    private sealed record Seed(SeededProfile Nurse, SeededProfile Doctor, SeededProfile Admin, ResidentId Resident, Guid EventId);

    private static async Task<Seed> SeedWithIndicationAsync()
    {
        var (nurse, _, eventId) = await SeedOwnEventAsync();
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId);
        var assessed = await StartAndSaveAsync(nurse, eventId);
        Assert.True((await BuildService(nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(nurse, eventId, assessed))).Ok);
        var revision = await MedicinaApplicationServiceTests.StartAndSaveMedicalAsync(doctor, eventId);
        Assert.True((await MedicinaApplicationServiceTests.BuildMedicina(doctor.ExternalSubject)
            .RegisterMedicalIndicationAsync(MedicinaApplicationServiceTests.Indication(doctor, eventId, revision))).Ok);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, nurse.CenterId, nurse.UnitId);
        return new Seed(nurse, doctor, admin, (await DetailAsync(nurse, eventId)).ResidentId, eventId);
    }

    private static async Task<MedicalIndicationListItem> NursingItemAsync(Seed seed)
    {
        var pending = await BuildService(seed.Nurse.ExternalSubject)
            .ListPendingIndicationsAsync(new ListPendingIndicationsCommand(seed.Nurse.ProfileScopeId, seed.Nurse.CenterId));
        Assert.True(pending.Ok, pending.Error?.Message);
        return Assert.Single(pending.Value!);
    }

    private static async Task<MedicalIndicationListItem> MedicineItemAsync(Seed seed)
    {
        var listed = await MedicinaApplicationServiceTests.BuildMedicina(seed.Doctor.ExternalSubject)
            .ListMedicalIndicationsAsync(new ListMedicalIndicationsCommand(seed.Doctor.ProfileScopeId, seed.Doctor.CenterId));
        Assert.True(listed.Ok, listed.Error?.Message);
        return Assert.Single(listed.Value!);
    }

    private static async Task DischargeByDeathAsync(Seed seed)
    {
        var died = await EstadoResidenteTests.Build(seed.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), ResidentDischargeReason.Fallecimiento, null));
        Assert.True(died.Ok, died.Error?.Message);
    }

    [Fact]
    public async Task Las_indicaciones_sin_cumplir_de_un_fallecido_siguen_en_las_listas_marcadas()
    {
        var seed = await SeedWithIndicationAsync();
        Assert.False((await NursingItemAsync(seed)).ResidentDeceased);
        Assert.False((await MedicineItemAsync(seed)).ResidentDeceased);

        await DischargeByDeathAsync(seed);

        var nursing = await NursingItemAsync(seed);
        Assert.True(nursing.ResidentDeceased);
        Assert.Equal(MedicalIndicationStatus.PendienteLectura, nursing.Indication.Status);
        Assert.True((await MedicineItemAsync(seed)).ResidentDeceased);
    }

    [Theory]
    // Lo que hace hoy la app (2026-12-12); falta que CJ confirme si Enfermería puede registrarlas después (bajas-ingresos-y-basal-cj, 4.1).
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
        Assert.Equal(MedicalIndicationStatus.Leida, (await NursingItemAsync(seed)).Indication.Status);
        await RecordAsync(done, done ? null : "El residente falleció antes de poder hacerla.");

        var detail = await DetailAsync(seed.Nurse, seed.EventId);
        Assert.Equal(done ? MedicalIndicationStatus.Realizada : MedicalIndicationStatus.NoRealizada, Assert.Single(detail.Medical.Indications).Status);
        Assert.Equal(ClinicalEventStatus.Cerrado, detail.Status);
    }

    [Fact]
    public async Task Las_de_un_suspendido_siguen_en_la_lista_marcadas_hasta_que_se_reanuda_su_atencion()
    {
        var seed = await SeedWithIndicationAsync();
        Assert.False((await NursingItemAsync(seed)).ResidentSuspended);
        var status = EstadoResidenteTests.Build(seed.Admin.ExternalSubject);

        Assert.True((await status.SuspendAsync(new SuspendResidentCommand(seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), null))).Ok);
        var suspended = await NursingItemAsync(seed);
        Assert.True(suspended.ResidentSuspended);
        Assert.False(suspended.ResidentDeceased);
        Assert.True((await MedicineItemAsync(seed)).ResidentSuspended);

        Assert.True((await status.ResumeAsync(seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident)).Ok);
        Assert.False((await NursingItemAsync(seed)).ResidentSuspended);
    }

    [Fact]
    public async Task Si_el_fallecimiento_se_registro_por_error_al_reactivar_se_quita_la_marca()
    {
        var seed = await SeedWithIndicationAsync();
        await DischargeByDeathAsync(seed);

        var reactivated = await EstadoResidenteTests.Build(seed.Admin.ExternalSubject).ReactivateAsync(new ReactivateResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), seed.Admin.UnitId, null, null));
        Assert.True(reactivated.Ok, reactivated.Error?.Message);

        Assert.False((await NursingItemAsync(seed)).ResidentDeceased);
    }
}
