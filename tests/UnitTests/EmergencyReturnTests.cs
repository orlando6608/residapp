using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;

namespace ResidApp.UnitTests;

/// <summary>Reglas de la vuelta de Urgencias en el mismo episodio (CJ, 2026-12-30, 1.1, 1.2 y 2.1; Orlando, 2027-01-02).</summary>
public class EmergencyReturnTests
{
    private static readonly DateTimeOffset Signed = new(2027, 1, 2, 10, 0, 42, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 18, 0, 0, TimeSpan.Zero);

    private static EmergencyReturn Return(
        DateTimeOffset? arrivedAt, HospitalReportStatus? report = HospitalReportStatus.SinInforme, string? whatToDo = null, string? location = null) =>
        new(arrivedAt, report, whatToDo, null, null, null, location);

    private static void Rejects(string code, Action action) => Assert.Equal(code, Assert.Throws<DomainValidationException>(action).Message);

    [Fact]
    public void Vuelta_ConInforme_ExigeResumirAlMenosUnApartado_CualquieraVale()
    {
        Rejects("EMERGENCY_RETURN_SUMMARY_REQUIRED", () => _ = new EmergencyReturn(Now, HospitalReportStatus.ConInforme, " ", null, "", null, "Archivador"));

        for (var filled = 0; filled < 4; filled++)
        {
            var texts = Enumerable.Range(0, 4).Select(i => i == filled ? "  Algo.  " : null).ToArray();
            var content = new EmergencyReturn(Now, HospitalReportStatus.ConInforme, texts[0], texts[1], texts[2], texts[3], null);
            Assert.Equal("Algo.", new[] { content.WhatToDo, content.TreatmentChanges, content.Checkups, content.WhenToConsult }[filled]);
        }
    }

    [Theory]
    [InlineData(HospitalReportStatus.SinInforme)]
    [InlineData(HospitalReportStatus.IncompletoOIlegible)]
    [InlineData(HospitalReportStatus.SinNuevasIndicaciones)]
    public void Vuelta_SinInformeCompleto_SeGuardaSoloConLaLlegada(HospitalReportStatus report) => Assert.Null(Return(Now, report).WhatToDo);

    [Fact]
    public void Vuelta_SinHoraSinInformeElegidoOConTextosDemasiadoLargos_SeRechaza()
    {
        Rejects("EMERGENCY_RETURN_INVALID", () => Return(null));
        Rejects("EMERGENCY_RETURN_INVALID", () => Return(Now, null));
        Rejects("EMERGENCY_RETURN_INVALID", () => Return(Now, (HospitalReportStatus)99));
        Rejects("EMERGENCY_RETURN_INVALID", () => Return(Now, whatToDo: new string('a', EmergencyReturn.MaxTextLength + 1)));
        Rejects("EMERGENCY_RETURN_INVALID", () => Return(Now, location: new string('a', EmergencyReturn.MaxLocationLength + 1)));
        Assert.Equal(EmergencyReturn.MaxTextLength, Return(Now, whatToDo: new string('a', EmergencyReturn.MaxTextLength)).WhatToDo!.Length);
    }

    [Fact]
    public void Llegada_EnElMismoMinutoDeLaFirma_Vale_AntesNo_NiEnElFuturo()
    {
        // Se escribe por minutos: a las 10:00 es el minuto en que se firmó (10:00:42).
        var minute = new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.Zero);
        Return(minute).RequireArrivalWithin(Signed, Now);
        Return(Now).RequireArrivalWithin(Signed, Now);
        Return(Now + UrgentProtocolEntry.ClockTolerance).RequireArrivalWithin(Signed, Now);

        Rejects("EMERGENCY_RETURN_ARRIVAL_INVALID", () => Return(minute.AddMinutes(-1)).RequireArrivalWithin(Signed, Now));
        Rejects("EMERGENCY_RETURN_ARRIVAL_INVALID", () => Return(Now + UrgentProtocolEntry.ClockTolerance + TimeSpan.FromSeconds(1)).RequireArrivalWithin(Signed, Now));
    }

    [Fact]
    public void PruebaDelHospital_ExigeComoConsta_YElDiaEsOpcional()
    {
        Rejects("HOSPITAL_MARK_SOURCE_REQUIRED", () => _ = new HospitalTest(null, null));
        Rejects("HOSPITAL_MARK_SOURCE_REQUIRED", () => _ = new HospitalTest((HospitalTestSource)99, null));

        var unknownDay = new HospitalTest(HospitalTestSource.LlamadaAlHospital, null);
        unknownDay.RequireDateWithin(Signed, Now);
        Assert.Null(unknownDay.Date);
    }

    [Fact]
    public void PruebaDelHospital_ElDiaVaDelDeLaDerivacionAlDeLaLlegada_ConLaHoraDelCentro()
    {
        // Las 23:30 del día 2 en UTC son las 00:30 del día 3 en el centro: cuenta el día del centro.
        var signed = new DateTimeOffset(2027, 1, 2, 23, 30, 0, TimeSpan.Zero);
        var arrived = new DateTimeOffset(2027, 1, 5, 23, 30, 0, TimeSpan.Zero);
        void Check(int day) => new HospitalTest(HospitalTestSource.Otra, new DateOnly(2027, 1, day)).RequireDateWithin(signed, arrived);

        Check(3);
        Check(6);
        Rejects("HOSPITAL_MARK_DATE_INVALID", () => Check(2));
        Rejects("HOSPITAL_MARK_DATE_INVALID", () => Check(7));
    }

    [Fact]
    public void Valoracion_ExigeUnoDeLosTresTextos_ConSuLimite()
    {
        Rejects("RETURN_ASSESSMENT_EMPTY", () => _ = new ReturnAssessment(null, "  ", ""));
        Rejects("EMERGENCY_RETURN_INVALID", () => _ = new ReturnAssessment(null, null, new string('a', ReturnAssessment.MaxTextLength + 1)));

        Assert.Equal("Como siempre.", new ReturnAssessment(" Como siempre. ", null, null).UsualState);
        Assert.Equal("Sin fiebre.", new ReturnAssessment(null, "Sin fiebre.", null).Changes);
        Assert.Equal("La herida.", new ReturnAssessment(null, null, "La herida.").Watch);
    }

    [Theory]
    [InlineData(SystemProfile.Auxiliar)]
    [InlineData(SystemProfile.Administracion)]
    [InlineData(SystemProfile.DireccionClinica)]
    [InlineData(null)]
    public void Pendiente_SoloLeTocaAEnfermeriaOMedicina(SystemProfile? responsible) =>
        Rejects("RETURN_PENDING_INVALID", () => _ = new ReturnPendingItem("El informe.", responsible, new DateOnly(2027, 1, 3), null));

    [Fact]
    public void Pendiente_ExigeTextoYFecha_YLaHoraEsOpcionalPorMinutos()
    {
        var date = new DateOnly(2027, 1, 3);
        Rejects("RETURN_PENDING_INVALID", () => _ = new ReturnPendingItem(" ", SystemProfile.Enfermeria, date, null));
        Rejects("RETURN_PENDING_INVALID", () => _ = new ReturnPendingItem("El informe.", SystemProfile.Enfermeria, null, null));
        Rejects("RETURN_PENDING_INVALID", () => _ = new ReturnPendingItem(new string('a', ReturnPendingItem.MaxTextLength + 1), SystemProfile.Enfermeria, date, null));

        Assert.Null(new ReturnPendingItem("El informe.", SystemProfile.Medicina, date, null).DueTime);
        Assert.Equal(new TimeOnly(9, 30), new ReturnPendingItem("El informe.", SystemProfile.Medicina, date, new TimeOnly(9, 30, 15)).DueTime);
    }

    [Fact]
    public void ResolverUnPendiente_SoloExigeNotaSiNoSeConsiguio_YAnuladoNoSePuedeElegir()
    {
        Assert.Null(new ReturnPendingResult(ReturnPendingOutcome.Conseguido, " ").Note);
        Assert.Equal("No lo tienen.", new ReturnPendingResult(ReturnPendingOutcome.NoConseguido, " No lo tienen. ").Note);

        Rejects("RETURN_PENDING_RESULT_INVALID", () => _ = new ReturnPendingResult(ReturnPendingOutcome.NoConseguido, " "));
        Rejects("RETURN_PENDING_RESULT_INVALID", () => _ = new ReturnPendingResult(ReturnPendingOutcome.Anulado, "Nota."));
        Rejects("RETURN_PENDING_RESULT_INVALID", () => _ = new ReturnPendingResult(null, "Nota."));
        Rejects("RETURN_PENDING_RESULT_INVALID", () => _ = new ReturnPendingResult(ReturnPendingOutcome.Conseguido, new string('a', ReturnPendingResult.MaxNoteLength + 1)));
    }

    [Fact]
    public void DeUnRegistroValeLoUltimo_SalvoQueSeaUnaAnulacion()
    {
        static ReturnEntry<ReturnAssessment> Entry(string? text, EmergencyReturnAmendmentReason? reason = null, bool mine = false) =>
            new(text is null, reason, text is null ? null : new ReturnAssessment(text, null, null), SystemProfile.Enfermeria, mine, Now);
        ReturnChain<ReturnAssessment> Chain(params ReturnEntry<ReturnAssessment>[] entries) => new(Guid.NewGuid(), entries);

        var corrected = Chain(Entry("Primera.", mine: true), Entry("Segunda.", EmergencyReturnAmendmentReason.DatoMalAnotado));
        var voided = Chain(Entry("Primera."), Entry(null, EmergencyReturnAmendmentReason.ResidenteEquivocado, mine: true));

        Assert.Equal(("Segunda.", true, false), (corrected.Current!.Content!.UsualState, corrected.AuthoredByCurrentAccount, corrected.WrongResident));
        Assert.Null(corrected.Void);
        Assert.Null(voided.Current);
        // Anularla no convierte en autor a quien la anuló.
        Assert.Equal((true, false), (voided.WrongResident, voided.AuthoredByCurrentAccount));
        Assert.Null(new EmergencyReturnDetail([], [voided], []).Current);
        Assert.True(new EmergencyReturnDetail([], [voided], []).Any);
        Assert.False(EmergencyReturnDetail.None.Any);
    }

    /// <summary>Cada motivo de rechazo del dominio y del script 0147 tiene su explicación: ninguno llega como «no disponible».</summary>
    [Theory]
    [InlineData("EMERGENCY_RETURN_INVALID")]
    [InlineData("EMERGENCY_RETURN_SUMMARY_REQUIRED")]
    [InlineData("EMERGENCY_RETURN_ARRIVAL_INVALID")]
    [InlineData("EMERGENCY_RETURN_REASON_REQUIRED")]
    [InlineData("EMERGENCY_RETURN_NOT_APPLICABLE")]
    [InlineData("RETURN_ASSESSMENT_EMPTY")]
    [InlineData("RETURN_ASSESSMENT_ONLY_AUTHOR")]
    [InlineData("RETURN_PENDING_INVALID")]
    [InlineData("RETURN_PENDING_RESULT_INVALID")]
    [InlineData("RETURN_PENDING_NEEDS_ESCALATION")]
    [InlineData("RETURN_PENDING_OPEN")]
    [InlineData("URGENT_PROTOCOL_ALREADY_USED")]
    [InlineData("ASSESSMENT_BEFORE_REFERRAL")]
    public void CadaRechazo_TieneSuExplicacion(string code)
    {
        var failure = ApplicationResultRunner.Normalize(new DomainValidationException(code));

        Assert.NotEqual(ApplicationFailureCode.Unavailable, failure.Code);
        Assert.True(ApplicationResultRunner.IsEmergencyReturnFailure(failure));
    }
}
