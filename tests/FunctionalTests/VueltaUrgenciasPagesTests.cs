using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;
using static ResidApp.FunctionalTests.CierreAlSuspenderPagesTests;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>La vuelta de Urgencias en el mismo episodio, por HTTP (CJ, 2026-12-30; plan aprobado por Orlando el 2027-01-02; scripts 0147 y 0149; dpo-residapp, 2027-01-02): lo
/// que ve y hace cada perfil en las pantallas, y cada lectura nueva fallando, que lo dice en vez de enseñarse como «no hay».</summary>
public class VueltaUrgenciasPagesTests(WebAppFactory factory) : IClassFixture<WebAppFactory>, IDisposable
{
    private const string Summary = "Curar la herida de la frente cada 48 horas (vuelta funcional).";
    private const string ReviewTitle = "Vueltas de Urgencias por revisar";
    private const string PendingsTitle = "Pendientes de la vuelta de Urgencias</h2>";
    private const string NoticesUnread = "No se ha podido comprobar si hay vueltas de Urgencias sin revisar o con algo pendiente. Vuelve a intentarlo.";

    public void Dispose() => factory.DisposeCopies();

    /// <summary>Un episodio derivado a Urgencias, con las sesiones de Enfermería y de Medicina. Area es la del perfil que lo lleva.</summary>
    private sealed record Referred(Seed Seed, HttpClient Nurse, HttpClient Doctor, string Area, string ResidentId, Guid EventId)
    {
        public HttpClient Lead => Area == "Medicina" ? Doctor : Nurse;

        public string DetailUrl => DetailUrlFor(Area);

        public string DetailUrlFor(string area) => $"/{area}/{(area == "Medicina" ? "Escalado" : "DetalleCambio")}?eventoId={EventId}";

        public async Task<string> RevisionAsync() =>
            (await ScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @EventId", new { EventId })).ToString();

        public Task<string> StateAsync() => ScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @EventId", new { EventId });

        /// <summary>Abre la pantalla de la vuelta, la rellena y la envía; devuelve la página final.</summary>
        public async Task<string> SendAsync(HttpClient client, string action, Dictionary<string, string> fields, string query = "", string prefix = "Form")
        {
            fields[$"{prefix}.EventoId"] = EventId.ToString();
            fields[$"{prefix}.Revision"] = await RevisionAsync();
            return await PostAsync(client, $"/VueltaUrgencias/{action}", $"/VueltaUrgencias/{action}?eventoId={EventId}{query}", fields);
        }

        public Task<string> RegisterAsync(HttpClient client, string summary = Summary) => SendAsync(client, "Registrar", new()
        {
            ["Form.LlegadaEn"] = CenterTime.Now.ToString("yyyy-MM-ddTHH:mm"), ["Form.Informe"] = "ConInforme", ["Form.QueHacer"] = summary,
            ["Form.Valoracion.EstadoHabitual"] = "Somnoliento respecto a lo habitual.",
        });
    }

    private static async Task<string> PageAsync(HttpClient client, string url) => await BodyAsync(await client.GetAsync(url));

    private async Task<Referred> SeedReferredAsync(string area, string name, string? indication = null)
    {
        var seed = await SeedAsync();
        var nurse = await LoginAsync(factory, seed.Nurse);
        var doctor = await LoginAsync(factory, seed.Doctor);
        var residentId = await CreateResidentAsync(await LoginAsync(factory, seed.Admin), seed, name);
        var s = new Referred(seed, nurse, doctor, area, residentId, await RegisterEventAsync(nurse, residentId));
        async Task StepAsync(HttpClient client, string where, string action, Dictionary<string, string> fields)
        {
            fields["Form.EventoId"] = s.EventId.ToString();
            fields["Form.Revision"] = await s.RevisionAsync();
            await PostAsync(client, $"/{where}/{action}", $"/{where}/{action}?eventoId={s.EventId}", fields);
        }
        async Task StartAsync(HttpClient client, string where) => await PostAsync(client, $"/{where}/EmpezarValoracion", s.DetailUrlFor(where),
            new() { ["eventoId"] = s.EventId.ToString(), ["revision"] = await s.RevisionAsync() });

        await StartAsync(nurse, "Enfermeria");
        await StepAsync(nurse, "Enfermeria", "Valoracion", new() { ["Form.Hallazgos"] = "Crepitantes en base derecha." });
        if (area == "Medicina")
        {
            await StepAsync(nurse, "Enfermeria", "Escalar", new() { ["Form.Motivo"] = "Disnea progresiva pese a oxigenoterapia." });
            await StartAsync(doctor, "Medicina");
            await StepAsync(doctor, "Medicina", "Valoracion", new() { ["Form.HallazgosExploracion"] = "Crepitantes bibasales." });
            if (indication is not null)
            {
                await StepAsync(doctor, "Medicina", "Indicacion", new() { ["Form.Texto"] = indication, ["Form.Criterio"] = "Antes del viernes." });
            }
        }
        await StepAsync(s.Lead, area, "ActivarProtocolo", []);
        var referral = await s.Lead.GetStringAsync($"/{area}/Derivar?eventoId={s.EventId}");
        var token = ExtractValue(referral, "__RequestVerificationToken");
        var preview = await BodyAsync(await s.Lead.PostAsync($"/{area}/Derivar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["Form.EventoId"] = s.EventId.ToString(), ["Form.Revision"] = await s.RevisionAsync(),
            ["Form.OperacionId"] = ExtractValue(referral, "Form.OperacionId"), ["Form.Motivo"] = "Desaturación que no remonta.", ["Form.Accion"] = "VistaPrevia",
        })));
        var signed = await BodyAsync(await s.Lead.PostAsync($"/{area}/Derivar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["Form.EventoId"] = s.EventId.ToString(), ["Form.Revision"] = ExtractValue(preview, "Form.Revision"),
            ["Form.OperacionId"] = ExtractValue(preview, "Form.OperacionId"), ["Form.Motivo"] = ExtractValue(preview, "Form.Motivo"),
            ["Form.Huella"] = ExtractValue(preview, "Form.Huella"), ["Form.Accion"] = "Firmar",
        })));
        Assert.Contains("Informe de derivación firmado.", signed);
        return s;
    }

    [Fact]
    public async Task Enfermeria_RegistraLaVuelta_SigueEnElMismoEpisodio_ResuelveUnPendiente_LlamaYCierra()
    {
        var s = await SeedReferredAsync("Enfermeria", "Residente Vuelta Enfermeria");
        var before = await PageAsync(s.Nurse, s.DetailUrl);
        Assert.Contains("Registrar la vuelta de Urgencias</a>", before);
        Assert.DoesNotContain("id=\"vuelta-urgencias\"", before);

        // La pantalla avisa de qué no autoriza y no ofrece dictado ni adjuntar el informe (dpo-residapp, condiciones 3, 8 y 13).
        var form = await PageAsync(s.Nurse, $"/VueltaUrgencias/Registrar?eventoId={s.EventId}");
        Assert.Contains("data-antes-de-revisar", form);
        Assert.Contains("autorizan a dar un fármaco", form);
        // Cada texto lleva su ayuda: los cuatro del informe y los tres de la valoración; dónde está el original, la suya.
        Assert.Equal(7, Regex.Count(form, Regex.Escape(EmergencyReturnDisplay.TextHelp)));
        Assert.Contains(EmergencyReturnDisplay.LocationHelp, form);
        var main = Regex.Match(form, "<main.*?</main>").Value;
        Assert.DoesNotContain("type=\"file\"", main);
        Assert.DoesNotContain("data-dictado", main);

        // Con informe y sin resumen no se guarda, y lo escrito sigue en la pantalla.
        var refused = await s.SendAsync(s.Nurse, "Registrar", new()
        {
            ["Form.LlegadaEn"] = CenterTime.Now.ToString("yyyy-MM-ddTHH:mm"), ["Form.Informe"] = "ConInforme", ["Form.UbicacionInforme"] = "Archivador de la planta",
        });
        Assert.Contains("resume al menos uno de los cuatro apartados", refused);
        Assert.Contains("value=\"Archivador de la planta\"", refused);
        Assert.Equal("PROTOCOLO_URGENTE", await s.StateAsync());

        var detail = await s.RegisterAsync(s.Nurse);
        Assert.Contains("Vuelta de Urgencias registrada. El episodio sigue abierto.", detail);
        Assert.Contains($">{EmergencyReturnDisplay.Badge}</span>", detail);
        Assert.Contains("id=\"vuelta-urgencias\"", detail);
        Assert.Contains(Summary, detail);
        Assert.Contains("Somnoliento respecto a lo habitual.", detail);
        // La valoración de antes se conserva y ya no se ofrece seguir con ella.
        Assert.Contains("Crepitantes en base derecha.", detail);
        Assert.Contains("Es de antes de la derivación a Urgencias", detail);
        Assert.DoesNotContain("Continuar valoración", detail);
        Assert.DoesNotContain(EmergencyReturnDisplay.PendingMedicalReview + "</span>", detail);
        // Medicina no lo ha revisado (no lleva el episodio): qué puede empezar Enfermería sigue a la vista.
        Assert.Contains("data-antes-de-revisar", detail);
        Assert.Contains(EmergencyReturnDisplay.Badge, await PageAsync(s.Nurse, "/Enfermeria/Ordinarios"));

        // Otra urgencia es un episodio nuevo: el protocolo no se ofrece otra vez.
        var decision = await PageAsync(s.Nurse, $"/Enfermeria/Decision?eventoId={s.EventId}");
        Assert.Contains("data-protocolo-ya-usado", decision);
        Assert.DoesNotContain("/Enfermeria/ActivarProtocolo", decision);

        // Un pendiente: Medicina no ve este episodio, así que solo cabe para Enfermería.
        var pendingForm = await PageAsync(s.Nurse, $"/VueltaUrgencias/Pendiente?eventoId={s.EventId}");
        Assert.Contains("data-medicina-no-lo-ve", pendingForm);
        Assert.DoesNotContain("value=\"Medicina\"", pendingForm);
        Assert.Contains(EmergencyReturnDisplay.TextHelp, pendingForm);
        Assert.Contains("Pendiente anotado.", await s.SendAsync(s.Nurse, "Pendiente", new()
        {
            ["Form.QueFalta"] = "Conseguir el informe del alta.", ["Form.Responsable"] = "Enfermeria",
            ["Form.FechaPrevista"] = CenterTime.Today.AddDays(-1).ToString("yyyy-MM-dd"),
        }));
        var home = await PageAsync(s.Nurse, "/Enfermeria");
        Assert.Contains(PendingsTitle, home);
        Assert.Contains($"href=\"{s.DetailUrl}\">Residente Vuelta Enfermeria</a>", home);
        Assert.Contains("<span class=\"badge text-bg-danger\">Vencido</span>", home);
        // En el Inicio no sale el texto (dpo-residapp, condición 11).
        Assert.DoesNotContain("Conseguir el informe del alta.", home);

        var blocked = await PageAsync(s.Nurse, $"/Enfermeria/Cerrar?eventoId={s.EventId}");
        Assert.Contains("id=\"aviso-pendientes-vuelta\"", blocked);
        Assert.Matches($"<a (?=[^>]*href=\"{Regex.Escape(s.DetailUrl)}#vuelta-urgencias\")[^>]*>detalle del evento</a>", blocked);
        Assert.Matches("<button type=\"submit\"[^>]*disabled[^>]*>Cerrar evento</button>", blocked);
        Assert.Contains(Summary, blocked);

        var pendingId = Regex.Match(await PageAsync(s.Nurse, s.DetailUrl), "/VueltaUrgencias/Resolver\\?eventoId=[0-9a-f-]{36}&pendienteId=([0-9a-f-]{36})").Groups[1].Value;
        Assert.Contains(EmergencyReturnDisplay.TextHelp, await PageAsync(s.Nurse, $"/VueltaUrgencias/Resolver?eventoId={s.EventId}&pendienteId={pendingId}"));
        Assert.Contains("explica por qué", await s.SendAsync(s.Nurse, "Resolver", new() { ["Form.PendienteId"] = pendingId, ["Form.Resultado"] = "NoConseguido" }, $"&pendienteId={pendingId}"));
        var resolved = await s.SendAsync(s.Nurse, "Resolver",
            new() { ["Form.PendienteId"] = pendingId, ["Form.Resultado"] = "NoConseguido", ["Form.Nota"] = "El hospital no lo tiene." }, $"&pendienteId={pendingId}");
        Assert.Contains("Pendiente resuelto.", resolved);
        Assert.Contains("Nota: El hospital no lo tiene.", resolved);
        Assert.DoesNotContain(PendingsTitle, await PageAsync(s.Nurse, "/Enfermeria"));

        // La llamada se anota desde su pantalla, también después de la vuelta.
        Assert.Contains("Intento de llamada registrado.", await s.SendAsync(s.Nurse, "Llamada", new()
        {
            ["Call.Contacto"] = "Su hija", ["Call.LlamadoEn"] = CenterTime.Now.ToString("yyyy-MM-ddTHH:mm"), ["Call.Resultado"] = "Contactado",
        }, prefix: "Call"));

        var closePage = await s.Nurse.GetStringAsync($"/Enfermeria/Cerrar?eventoId={s.EventId}");
        Assert.DoesNotContain("aviso-pendientes-vuelta", closePage);
        await PostAsync(s.Nurse, "/Enfermeria/Cerrar", $"/Enfermeria/Cerrar?eventoId={s.EventId}", new()
        {
            ["Form.EventoId"] = s.EventId.ToString(), ["Form.Revision"] = await s.RevisionAsync(), ["Form.OperacionId"] = ExtractValue(closePage, "Form.OperacionId"),
            ["Form.Comunicacion"] = "Preparar", ["Form.TipoComunicacion"] = "Relevante", ["Form.TextoComunicacion"] = "Ha vuelto de Urgencias y está tranquilo.",
        });
        Assert.Equal("CERRADO", await s.StateAsync());
        // Cerrado, lo anotado se sigue leyendo, ya no se corrige y solo se puede anular.
        var closed = await PageAsync(s.Nurse, s.DetailUrl);
        Assert.Contains(Summary, closed);
        Assert.DoesNotContain("/VueltaUrgencias/Corregir", closed);
        Assert.Contains("/VueltaUrgencias/Anular", closed);
    }

    [Fact]
    public async Task Medicina_VeEnSuInicioLaVueltaQueAnotaEnfermeria_HastaQueLaValora()
    {
        var s = await SeedReferredAsync("Medicina", "Residente Vuelta Medicina");

        var nurseDetail = await s.RegisterAsync(s.Nurse);
        Assert.Contains("Vuelta de Urgencias registrada.", nurseDetail);
        Assert.Contains($">{EmergencyReturnDisplay.PendingMedicalReview}</span>", nurseDetail);
        Assert.Contains("data-antes-de-revisar", nurseDetail);
        Assert.Contains("Vueltas de Urgencias pendientes de revisión por Medicina", await PageAsync(s.Nurse, "/Enfermeria"));

        var home = await PageAsync(s.Doctor, "/Medicina");
        Assert.Contains(ReviewTitle, home);
        Assert.Contains($"href=\"{s.DetailUrl}\">Residente Vuelta Medicina</a>", home);
        Assert.DoesNotContain(Summary, home);
        Assert.Contains(EmergencyReturnDisplay.Badge, await PageAsync(s.Doctor, "/Medicina/Escalados"));
        var detail = await PageAsync(s.Doctor, s.DetailUrl);
        Assert.Contains(Summary, detail);
        // La valoración de Enfermería no la puede corregir Medicina; sí añadir la suya.
        Assert.DoesNotContain("Corregir esta valoración", detail);

        var valued = await s.SendAsync(s.Doctor, "Valorar", new() { ["Form.Valoracion.Cambios"] = "Sin fiebre desde el alta." });
        Assert.Contains("Valoración de la vuelta guardada.", valued);
        Assert.Contains("Sin fiebre desde el alta.", valued);
        Assert.DoesNotContain(EmergencyReturnDisplay.PendingMedicalReview + "</span>", valued);
        // Ya revisado, «Antes de que Medicina lo revise» no sale a ninguno de los dos.
        Assert.DoesNotContain("data-antes-de-revisar", valued);
        Assert.DoesNotContain("data-antes-de-revisar", await PageAsync(s.Nurse, $"/Enfermeria/DetalleCambio?eventoId={s.EventId}"));
        Assert.DoesNotContain(ReviewTitle, await PageAsync(s.Doctor, "/Medicina"));
        Assert.DoesNotContain("Vueltas de Urgencias pendientes de revisión por Medicina", await PageAsync(s.Nurse, "/Enfermeria"));

        // Dirección ve cuándo volvió, sin el resumen.
        var direction = await LoginAsync(factory, s.Seed.Direction);
        var referrals = await PageAsync(direction, "/Direccion/Derivaciones");
        Assert.Contains("Vuelta de Urgencias", referrals);
        Assert.DoesNotContain("Sin anotar", referrals);
        Assert.DoesNotContain(Summary, referrals);
        var episode = await PageAsync(direction, $"/Direccion/Episodio?eventoId={s.EventId}");
        Assert.DoesNotContain(Summary, episode);
    }

    [Fact]
    public async Task AnuladaPorResidenteEquivocado_ElTextoNoSaleEnNingunaPantalla_YLoDice()
    {
        var s = await SeedReferredAsync("Medicina", "Residente Vuelta Equivocada");
        await s.RegisterAsync(s.Nurse);
        var returnId = Regex.Match(await PageAsync(s.Nurse, s.DetailUrlFor("Enfermeria")), "/VueltaUrgencias/Corregir\\?eventoId=[0-9a-f-]{36}&registroId=([0-9a-f-]{36})").Groups[1].Value;
        var corrected = await s.SendAsync(s.Nurse, "Corregir", new()
        {
            ["Form.RegistroId"] = returnId, ["Form.LlegadaEn"] = CenterTime.Now.ToString("yyyy-MM-ddTHH:mm"), ["Form.Informe"] = "ConInforme",
            ["Form.QueHacer"] = "Curar la herida cada 24 horas (vuelta funcional).",
        }, $"&registroId={returnId}");
        // Lo anterior se conserva, marcado.
        Assert.Contains(">Sustituida</span>", corrected);
        Assert.Contains(Summary, corrected);
        string[] urls =
        [
            s.DetailUrlFor("Enfermeria"), $"/Enfermeria/LineaTemporal?residenteId={s.ResidentId}", $"/Enfermeria/Historial?residenteId={s.ResidentId}", "/Enfermeria",
        ];
        Assert.Contains("vuelta funcional", await PageAsync(s.Nurse, urls[1]));

        var confirm = await PageAsync(s.Nurse, $"/VueltaUrgencias/Anular?eventoId={s.EventId}&clase=Vuelta&registroId={returnId}");
        Assert.Contains("data-residente-equivocado", confirm);
        Assert.Contains("el texto deja de verse en toda la aplicación", confirm);
        var voided = await s.SendAsync(s.Nurse, "Anular", new()
        {
            ["Form.Clase"] = "Vuelta", ["Form.RegistroId"] = returnId, ["Form.Motivo"] = "ResidenteEquivocado", ["Form.AnularResto"] = "true",
        }, $"&clase=Vuelta&registroId={returnId}");

        Assert.Contains("Registro de la vuelta: se ha anulado.", voided);
        Assert.Contains(EmergencyReturnDisplay.WrongResident, voided);
        Assert.Contains("Registrar la vuelta de Urgencias</a>", voided);
        foreach (var page in new[] { voided }.Concat(await Task.WhenAll(urls.Select(u => PageAsync(s.Nurse, u)))).Append(await PageAsync(s.Doctor, s.DetailUrl)))
        {
            Assert.DoesNotContain("vuelta funcional", page);
            Assert.DoesNotContain("Somnoliento respecto a lo habitual.", page);
        }
        Assert.Contains(EmergencyReturnDisplay.WrongResident, await PageAsync(s.Nurse, urls[1]));
        Assert.Equal("PROTOCOLO_URGENTE_MEDICO", await s.StateAsync());
    }

    [Fact]
    public async Task UnPendienteAnuladoPorOtroMotivo_SePuedeMarcarDespuesComoDeOtroResidente()
    {
        const string text = "Pedir la cita del oculista (vuelta funcional).";
        var s = await SeedReferredAsync("Enfermeria", "Residente Vuelta Anulada Antes");
        await s.RegisterAsync(s.Nurse);
        var noted = await s.SendAsync(s.Nurse, "Pendiente", new()
        {
            ["Form.QueFalta"] = text, ["Form.Responsable"] = "Enfermeria", ["Form.FechaPrevista"] = CenterTime.Today.ToString("yyyy-MM-dd"),
        });
        var id = Regex.Match(noted, "clase=Pendiente&registroId=([0-9a-f-]{36})").Groups[1].Value;
        var query = $"&clase=Pendiente&registroId={id}";
        Task<string> VoidAsync(string reason) => s.SendAsync(s.Nurse, "Anular", new() { ["Form.Clase"] = "Pendiente", ["Form.RegistroId"] = id, ["Form.Motivo"] = reason }, query);

        // Mal anotado: se anula y el texto se sigue viendo, con la forma de ocultarlo si era de otra persona.
        var voided = await VoidAsync("DatoMalAnotado");
        Assert.Contains(text, voided);
        Assert.Contains("Era de otro residente</a>", voided);
        var confirm = await PageAsync(s.Nurse, $"/VueltaUrgencias/Anular?eventoId={s.EventId}{query}");
        Assert.Contains("Ya se anuló por otro motivo y su texto se sigue viendo.", confirm);
        Assert.Contains(text, confirm);
        Assert.Contains("value=\"ResidenteEquivocado\"", confirm);
        Assert.DoesNotContain("value=\"DatoMalAnotado\"", confirm);

        var hidden = await VoidAsync("ResidenteEquivocado");
        Assert.DoesNotContain(text, hidden);
        Assert.Contains(EmergencyReturnDisplay.WrongResident, hidden);
        Assert.DoesNotContain("Era de otro residente</a>", hidden);
        Assert.Contains("Eso ya no se puede hacer", await PageAsync(s.Nurse, $"/VueltaUrgencias/Anular?eventoId={s.EventId}{query}"));
        Assert.Equal("EN_VALORACION", await s.StateAsync());
    }

    [Fact]
    public async Task SiFalleceConUnPendienteAbierto_ElDetalleDiceQueQuedoSinResolver()
    {
        var s = await SeedReferredAsync("Enfermeria", "Residente Vuelta Fallecido");
        await s.RegisterAsync(s.Nurse);
        await s.SendAsync(s.Nurse, "Pendiente", new()
        {
            ["Form.QueFalta"] = "Conseguir el informe.", ["Form.Responsable"] = "Enfermeria", ["Form.FechaPrevista"] = CenterTime.Today.AddDays(-1).ToString("yyyy-MM-dd"),
        });
        var admin = await LoginAsync(factory, s.Seed.Admin);
        await PostAsync(admin, "/Administracion/DarDeBaja", $"/Administracion/DarDeBaja?residenteId={s.ResidentId}", new()
        {
            ["Form.ResidenteId"] = s.ResidentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Motivo"] = "Fallecimiento",
        });
        Assert.Equal("CERRADO", await s.StateAsync());

        var detail = await PageAsync(s.Nurse, s.DetailUrl);

        Assert.Contains(">Sin resolver al cerrar</span>", detail);
        Assert.DoesNotContain(">Vencido</span>", detail);
        Assert.DoesNotContain("/VueltaUrgencias/Resolver", detail);
    }

    [Fact]
    public async Task ConLaPantallaAbiertaDesdeAntes_NoSeGuarda_YLoEscritoSigueAhi()
    {
        var s = await SeedReferredAsync("Enfermeria", "Residente Vuelta Conflicto");
        var page = await s.Nurse.GetStringAsync($"/VueltaUrgencias/Registrar?eventoId={s.EventId}");
        var revision = await s.RevisionAsync();
        await s.RegisterAsync(s.Nurse);

        var conflict = await BodyAsync(await s.Nurse.PostAsync("/VueltaUrgencias/Registrar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["Form.EventoId"] = s.EventId.ToString(), ["Form.Revision"] = revision,
            ["Form.LlegadaEn"] = CenterTime.Now.ToString("yyyy-MM-ddTHH:mm"), ["Form.Informe"] = "ConInforme", ["Form.QueHacer"] = "Lo que he escrito yo.",
        })));

        Assert.Contains("Lo que he escrito yo.", conflict);
        Assert.DoesNotContain("Vuelta de Urgencias registrada.", conflict);
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.vueltas_urgencias WHERE evento_id = @EventId", new { s.EventId }));
        // Y abrir la pantalla otra vez lleva al detalle, que dice que ya no se puede.
        Assert.Contains("Eso ya no se puede hacer", await PageAsync(s.Nurse, $"/VueltaUrgencias/Registrar?eventoId={s.EventId}"));
    }

    [Theory]
    [InlineData("Medicina")]
    [InlineData("Direction")]
    [InlineData("Admin")]
    public async Task QuienNoVeElEpisodioOTieneOtroPerfil_NoAbreNiGuardaNada(string who)
    {
        var s = await SeedReferredAsync("Enfermeria", "Residente Vuelta Ajena");
        var client = who switch
        {
            "Medicina" => s.Doctor,
            "Direction" => await LoginAsync(factory, s.Seed.Direction),
            _ => await LoginAsync(factory, s.Seed.Admin),
        };

        Assert.DoesNotContain("Residente Vuelta Ajena</h1>", await PageAsync(client, $"/VueltaUrgencias/Registrar?eventoId={s.EventId}"));
        var posted = await BodyAsync(await client.PostAsync("/VueltaUrgencias/Registrar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await client.GetStringAsync("/ProfileScope/Select?cambiar=true"), "__RequestVerificationToken"),
            ["Form.EventoId"] = s.EventId.ToString(), ["Form.Revision"] = await s.RevisionAsync(), ["Form.LlegadaEn"] = CenterTime.Now.ToString("yyyy-MM-ddTHH:mm"),
            ["Form.Informe"] = "ConInforme", ["Form.QueHacer"] = Summary,
        })));

        Assert.DoesNotContain("Vuelta de Urgencias registrada.", posted);
        Assert.Equal("PROTOCOLO_URGENTE", await s.StateAsync());
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task ElInicio_SiNoSePuedenLeerLosAvisosDeLaVuelta_LoDice(string area)
    {
        var s = await SeedReferredAsync("Medicina", "Residente Vuelta Sin Leer");
        await s.RegisterAsync(s.Nurse);
        var subject = area == "Medicina" ? s.Seed.Doctor : s.Seed.Nurse;
        var failing = await LoginAsync(Failing(services =>
            FailMethod<IEmergencyReturnRepository>(services, nameof(IEmergencyReturnRepository.ListNoticesAsync))), subject);

        var unread = await PageAsync(failing, $"/{area}");

        Assert.Contains("data-avisos-vuelta-sin-leer", unread);
        Assert.Contains(NoticesUnread, unread);
        Assert.DoesNotContain("Residente Vuelta Sin Leer</a> · ", unread);
        Assert.DoesNotContain(NoticesUnread, await PageAsync(s.Lead, $"/{s.Area}"));
    }

    [Fact]
    public async Task SiElEpisodioNoSePuedeLeer_AlGuardarDiceQueNoSeHaGuardado()
    {
        var s = await SeedReferredAsync("Enfermeria", "Residente Vuelta Lectura Fallida");
        var page = await s.Nurse.GetStringAsync($"/VueltaUrgencias/Registrar?eventoId={s.EventId}");
        var failing = await LoginAsync(Failing(services => FailMethod<IChangeInboxDirectory>(services, nameof(IChangeInboxDirectory.FindAsync))), s.Seed.Nurse);

        // Abrir la pantalla lleva a otra, que dice por qué; no se enseña un formulario a medias.
        var opened = await PageAsync(failing, $"/VueltaUrgencias/Registrar?eventoId={s.EventId}");
        Assert.Contains(UnreadRedirectNoticeFilter.OpeningMessage, opened);
        Assert.DoesNotContain("Form.LlegadaEn", opened);
        var posted = await BodyAsync(await failing.PostAsync("/VueltaUrgencias/Registrar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await failing.GetStringAsync("/ProfileScope/Select?cambiar=true"), "__RequestVerificationToken"),
            ["Form.EventoId"] = s.EventId.ToString(), ["Form.Revision"] = ExtractValue(page, "Form.Revision"),
            ["Form.LlegadaEn"] = CenterTime.Now.ToString("yyyy-MM-ddTHH:mm"), ["Form.Informe"] = "ConInforme", ["Form.QueHacer"] = Summary,
        })));

        Assert.Contains(UnreadRedirectNoticeFilter.SendingMessage, posted);
        Assert.Equal("PROTOCOLO_URGENTE", await s.StateAsync());
    }

    [Fact]
    public async Task SinLaZonaDelCentro_NoSePrecargaLaHora_NiSeGuarda_YLoEscritoSigueAhi()
    {
        var s = await SeedReferredAsync("Enfermeria", "Residente Vuelta Sin Zona");
        var failing = await LoginAsync(Failing(BreakCenterZone), s.Seed.Nurse);
        const string prefilled = "name=\"Form\\.LlegadaEn\"[^>]*value=\"\\d";
        Assert.Matches(prefilled, await s.Nurse.GetStringAsync($"/VueltaUrgencias/Registrar?eventoId={s.EventId}"));
        Assert.DoesNotMatch(prefilled, await failing.GetStringAsync($"/VueltaUrgencias/Registrar?eventoId={s.EventId}"));

        var refused = await s.RegisterAsync(failing);

        Assert.Contains(UnreadCenterData.TimeNotSaved, refused);
        Assert.Contains(Summary, refused);
        Assert.Equal("PROTOCOLO_URGENTE", await s.StateAsync());

        await s.RegisterAsync(s.Nurse);
        var call = await s.SendAsync(failing, "Llamada", new()
        {
            ["Call.Contacto"] = "Su hija", ["Call.LlamadoEn"] = CenterTime.Now.ToString("yyyy-MM-ddTHH:mm"), ["Call.Resultado"] = "Contactado", ["Call.Nota"] = "Nota ya escrita",
        }, prefix: "Call");
        Assert.Contains(UnreadCenterData.TimeNotSaved, call);
        Assert.Contains("Nota ya escrita", call);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.intentos_llamada_familia WHERE evento_id = @EventId", new { s.EventId }));
    }

    // ---- Entrega 2 (script 0149): la indicación que se hizo en el hospital y el episodio de otra urgencia ----

    private const string IndicationText = "Radiografía de tórax (indicación funcional).";

    /// <summary>Un episodio de Medicina con una indicación de antes de derivar, ya leída, y la vuelta registrada. Devuelve la dirección de «Se hizo en el hospital».</summary>
    private async Task<(Referred S, string Query)> SeedIndicationToMarkAsync(string name)
    {
        var s = await SeedReferredAsync("Medicina", name, IndicationText);
        var id = await ScalarAsync<Guid>("SELECT id FROM dbo.indicaciones_medicas WHERE evento_id = @EventId", new { s.EventId });
        await PostAsync(s.Nurse, "/Enfermeria/ProgresoIndicacion", "/Enfermeria/Indicaciones",
            new() { ["eventoId"] = s.EventId.ToString(), ["indicacionId"] = id.ToString(), ["revision"] = "1" });
        Assert.DoesNotContain("Se hizo en el hospital", await PageAsync(s.Nurse, "/Enfermeria/Indicaciones"));
        await s.RegisterAsync(s.Nurse);
        return (s, $"&indicacionId={id}");
    }

    private static Dictionary<string, string> Marked(string query, string? source = "InformeDelHospital", string? day = null, bool missingResult = false)
    {
        var fields = new Dictionary<string, string> { ["Form.IndicacionId"] = query[^36..], ["Form.FechaPrueba"] = day ?? "", ["Form.FaltaResultado"] = missingResult ? "true" : "false" };
        if (source is not null)
        {
            fields["Form.Fuente"] = source;
        }
        return fields;
    }

    [Fact]
    public async Task SeHizoEnElHospital_SeMarcaDesdeIndicaciones_SiguePorElResultado_YSeVeYSeAnulaEnElDetalle()
    {
        var (s, query) = await SeedIndicationToMarkAsync("Residente Prueba Hospital");
        var nurseDetail = s.DetailUrlFor("Enfermeria");
        var url = $"/VueltaUrgencias/RealizadaEnHospital?eventoId={s.EventId}{query}";
        Assert.Contains($"href=\"{url}\"", await PageAsync(s.Nurse, "/Enfermeria/Indicaciones"));
        var form = await PageAsync(s.Nurse, url);
        Assert.Contains(IndicationText, form);
        Assert.Contains("Si te lo han dicho y no está confirmado, no la marques: sigue pendiente.", form);

        // Sin decir cómo consta no se guarda, y un día de antes de derivar tampoco: lo elegido sigue en la pantalla.
        Assert.Contains("Elige cómo consta que se hizo.", await s.SendAsync(s.Nurse, "RealizadaEnHospital", Marked(query, source: null), query));
        var wrongDay = await s.SendAsync(s.Nurse, "RealizadaEnHospital", Marked(query, day: CenterTime.Today.AddDays(-1).ToString("yyyy-MM-dd")), query);
        Assert.Contains("el día de la prueba no puede ser anterior al de la derivación", wrongDay);
        Assert.Matches("<input (?=[^>]*value=\"InformeDelHospital\")[^>]*checked", wrongDay);

        // Falta el resultado: al guardar sigue en «Anotar un pendiente», con el mensaje.
        var pending = await s.SendAsync(s.Nurse, "RealizadaEnHospital", Marked(query, day: CenterTime.Today.ToString("yyyy-MM-dd"), missingResult: true), query);
        Assert.Contains("Indicación marcada como realizada en el hospital. Anota ahora el pendiente para conseguir el resultado.", pending);
        Assert.Contains("name=\"Form.QueFalta\"", pending);

        Assert.DoesNotContain(IndicationText, await PageAsync(s.Nurse, "/Enfermeria/Indicaciones"));
        foreach (var (client, page) in new[] { (s.Nurse, nurseDetail), (s.Doctor, s.DetailUrl) })
        {
            var detail = await PageAsync(client, page);
            Assert.Contains($">{MedicalIndicationDisplay.DoneInHospital}</span>", detail);
            Assert.Matches($"Consta por: Informe del hospital\\.\\s+Se hizo el {CenterTime.Today:dd/MM/yyyy}\\.", detail);
            Assert.Contains(client == s.Nurse ? "Anotado por ti el" : "Anotado por otro profesional de Enfermería el", detail);
            // Solo la quita Enfermería.
            Assert.Equal(client == s.Nurse, detail.Contains("Anular esta marca</a>"));
        }
        Assert.Contains("Indicación realizada en el hospital", await PageAsync(s.Nurse, $"/Enfermeria/LineaTemporal?residenteId={s.ResidentId}"));
        Assert.DoesNotContain($"action=\"{url}", await PageAsync(s.Doctor, url));

        var confirm = await PageAsync(s.Nurse, $"/VueltaUrgencias/AnularRealizada?eventoId={s.EventId}{query}");
        Assert.Contains("La indicación vuelve a estar pendiente en «Indicaciones»", confirm);
        var voided = await s.SendAsync(s.Nurse, "AnularRealizada", new() { ["Form.IndicacionId"] = query[^36..] }, query);
        Assert.Contains("Marca «Realizada en el hospital» anulada.", voided);
        Assert.DoesNotContain("data-marca-hospital", voided);
        Assert.Contains($"href=\"{url}\"", await PageAsync(s.Nurse, "/Enfermeria/Indicaciones"));
        Assert.Contains("Marca «Realizada en el hospital» anulada", await PageAsync(s.Nurse, $"/Enfermeria/LineaTemporal?residenteId={s.ResidentId}"));
        Assert.Contains("Eso ya no se puede hacer", await PageAsync(s.Nurse, $"/VueltaUrgencias/AnularRealizada?eventoId={s.EventId}{query}"));
    }

    [Fact]
    public async Task LaMarca_SinDiaConocidoLoDice_AlAnularLaVueltaAvisa_YCerradoDejaDeDecirQueSeHizo()
    {
        var (s, query) = await SeedIndicationToMarkAsync("Residente Prueba Cerrado");
        var detail = await s.SendAsync(s.Nurse, "RealizadaEnHospital", Marked(query, "LlamadaAlHospital"), query);
        Assert.Contains("Indicación marcada como realizada en el hospital.", detail);
        Assert.Contains($"{EmergencyReturnDisplay.TestDateUnknown}.", detail);

        var returnId = Regex.Match(detail, "/VueltaUrgencias/Corregir\\?eventoId=[0-9a-f-]{36}&registroId=([0-9a-f-]{36})").Groups[1].Value;
        var voiding = await PageAsync(s.Nurse, $"/VueltaUrgencias/Anular?eventoId={s.EventId}&clase=Vuelta&registroId={returnId}");
        Assert.Contains("data-marcas-hospital", voiding);
        Assert.Contains("los pendientes y las marcas «Realizada en el hospital»", voiding);

        await s.SendAsync(s.Nurse, "Llamada", new()
        {
            ["Call.Contacto"] = "Su hija", ["Call.LlamadoEn"] = CenterTime.Now.ToString("yyyy-MM-ddTHH:mm"), ["Call.Resultado"] = "Contactado",
        }, prefix: "Call");
        var close = await s.Doctor.GetStringAsync($"/Medicina/Cerrar?eventoId={s.EventId}");
        await PostAsync(s.Doctor, "/Medicina/Cerrar", $"/Medicina/Cerrar?eventoId={s.EventId}", new()
        {
            ["Form.EventoId"] = s.EventId.ToString(), ["Form.Revision"] = await s.RevisionAsync(), ["Form.OperacionId"] = ExtractValue(close, "Form.OperacionId"),
            ["Form.Comunicacion"] = "Preparar", ["Form.TipoComunicacion"] = "Relevante", ["Form.TextoComunicacion"] = "Ha vuelto de Urgencias y está tranquilo.",
        });
        Assert.Equal("CERRADO", await s.StateAsync());

        Assert.Contains("El episodio sigue cerrado y la indicación no vuelve a quedar pendiente", await PageAsync(s.Nurse, $"/VueltaUrgencias/AnularRealizada?eventoId={s.EventId}{query}"));
        var voided = await s.SendAsync(s.Nurse, "AnularRealizada", new() { ["Form.IndicacionId"] = query[^36..] }, query);
        foreach (var page in new[] { voided, await PageAsync(s.Doctor, s.DetailUrl) })
        {
            Assert.Contains($">{MedicalIndicationDisplay.HospitalMarkVoided}</span>", page);
            Assert.DoesNotContain($">{MedicalIndicationDisplay.DoneInHospital}</span>", page);
            Assert.DoesNotContain("Anular esta marca</a>", page);
        }
        Assert.Equal("CERRADO", await s.StateAsync());
    }

    [Fact]
    public async Task LaMarca_SinLaZonaDelCentro_NoSeGuardaConDia_YSinDiaSi()
    {
        var (s, query) = await SeedIndicationToMarkAsync("Residente Prueba Sin Zona");
        var failing = await LoginAsync(Failing(BreakCenterZone), s.Seed.Nurse);

        var refused = await s.SendAsync(failing, "RealizadaEnHospital", Marked(query, day: CenterTime.Today.ToString("yyyy-MM-dd")), query);

        Assert.Contains(UnreadCenterData.TimeNotSaved, refused);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.indicaciones_hospital WHERE evento_id = @EventId", new { s.EventId }));
        Assert.Contains("Indicación marcada como realizada en el hospital.", await s.SendAsync(failing, "RealizadaEnHospital", Marked(query), query));
    }

    private static async Task<string> RegisterFromAsync(Referred s, HttpClient client, string area, string observation)
    {
        var url = $"/{area}/RegistrarEvento?residenteId={s.ResidentId}&episodioAnteriorId={s.EventId}";
        var page = await client.GetStringAsync(url);
        return await SendEventAsync(client, area, url, new()
        {
            ["ResidenteId"] = s.ResidentId, ["OperacionId"] = ExtractValue(page, "OperacionId"), ["EpisodioAnteriorId"] = ExtractValue(page, "EpisodioAnteriorId"),
            ["Observacion"] = observation, ["Clasificacion"] = "Prioritario",
        });
    }

    private static Task<string> SendEventAsync(HttpClient client, string area, string url, Dictionary<string, string> fields) => PostAsync(client, $"/{area}/RegistrarEvento", url, fields);

    private static Task<Guid> LatestEventAsync(Referred s) => ScalarAsync<Guid>(
        "SELECT TOP (1) id FROM dbo.eventos_asistenciales WHERE residente_id = @id ORDER BY recibido_en DESC", new { id = Guid.Parse(s.ResidentId) });

    [Theory]
    [InlineData("Enfermeria", "Decision")]
    [InlineData("Medicina", "Conducta")]
    public async Task OtraUrgencia_DesdeCualquieraDeSusBotones_QuedaEnlazada_YLosDosDetallesLoDicen(string area, string decision)
    {
        var s = await SeedReferredAsync(area, $"Residente Otra Urgencia {area}");
        var detail = await s.RegisterAsync(s.Lead);
        await s.SendAsync(s.Lead, "Pendiente", new()
        {
            ["Form.QueFalta"] = "Conseguir el informe del alta.", ["Form.Responsable"] = area, ["Form.FechaPrevista"] = CenterTime.Today.ToString("yyyy-MM-dd"),
        });
        var link = $"/{area}/RegistrarEvento?residenteId={s.ResidentId}&episodioAnteriorId={s.EventId}";
        Assert.Contains($"href=\"{link}\"", detail);
        Assert.Contains($"href=\"{link}\"", await PageAsync(s.Lead, $"/{area}/{decision}?eventoId={s.EventId}"));
        Assert.DoesNotContain("data-episodio-", detail);
        var form = await PageAsync(s.Lead, link);
        Assert.Contains("data-episodio-origen", form);
        Assert.Contains("No hace falta cerrar el anterior", form);
        // Desde la ficha del residente, como siempre: sin enlace ni aviso.
        Assert.DoesNotContain("data-episodio-origen", await PageAsync(s.Lead, $"/{area}/RegistrarEvento?residenteId={s.ResidentId}"));

        await RegisterFromAsync(s, s.Lead, area, "Otra caída esta noche.");
        var next = s with { EventId = await LatestEventAsync(s) };
        Assert.NotEqual(s.EventId, next.EventId);

        var newDetail = await PageAsync(s.Lead, next.DetailUrl);
        Assert.Contains("data-episodio-anterior", newDetail);
        Assert.Contains("Registrado desde el episodio del", newDetail);
        Assert.Contains("Pendiente de la vuelta: Conseguir el informe del alta.", newDetail);
        Assert.Contains("Nada pasa solo de un episodio a otro", newDetail);
        Assert.Matches($"<a (?=[^>]*href=\"{Regex.Escape(s.DetailUrl)}\")[^>]*>Abrir el episodio anterior</a>", newDetail);
        var oldDetail = await PageAsync(s.Lead, s.DetailUrl);
        Assert.Contains("data-episodio-nuevo", oldDetail);
        Assert.Matches($"<a (?=[^>]*href=\"{Regex.Escape(next.DetailUrl)}\")[^>]*>Abrir el episodio nuevo</a>", oldDetail);
        // Todavía no se ha derivado: no se dice que lo sea.
        Assert.DoesNotContain("Se derivó otra vez", oldDetail);
        var timeline = await PageAsync(s.Lead, $"/{area}/LineaTemporal?residenteId={s.ResidentId}");
        Assert.Contains("Registrado desde el episodio del", timeline);
        Assert.Contains("Desde este se registró otro el", timeline);
    }

    [Fact]
    public async Task ElEpisodioAnteriorQueMedicinaNoVe_SoloSeDiceQueExiste()
    {
        var s = await SeedReferredAsync("Enfermeria", "Residente Otra Urgencia Oculta");
        await s.RegisterAsync(s.Nurse);
        await RegisterFromAsync(s, s.Nurse, "Enfermeria", "Otra caída esta noche.");
        var next = s with { EventId = await LatestEventAsync(s) };
        await PostAsync(s.Nurse, "/Enfermeria/EmpezarValoracion", next.DetailUrl, new() { ["eventoId"] = next.EventId.ToString(), ["revision"] = await next.RevisionAsync() });
        foreach (var (action, field, text) in new[] { ("Valoracion", "Form.Hallazgos", "Contusión en la frente."), ("Escalar", "Form.Motivo", "Cefalea que no cede.") })
        {
            await PostAsync(s.Nurse, $"/Enfermeria/{action}", $"/Enfermeria/{action}?eventoId={next.EventId}",
                new() { ["Form.EventoId"] = next.EventId.ToString(), ["Form.Revision"] = await next.RevisionAsync(), [field] = text });
        }

        foreach (var url in new[] { next.DetailUrlFor("Medicina"), $"/Medicina/LineaTemporal?residenteId={s.ResidentId}" })
        {
            var page = await PageAsync(s.Doctor, url);
            Assert.Contains("Cefalea que no cede.", page);
            Assert.Contains(EmergencyReturnDisplay.HiddenLink, page);
            Assert.DoesNotContain(s.EventId.ToString(), page);
            Assert.DoesNotContain("Registrado desde el episodio del", page);
        }
        // Y desde la dirección escrita a mano tampoco se enlaza con él: el aviso no dice por qué.
        var form = await PageAsync(s.Doctor, $"/Medicina/RegistrarEvento?residenteId={s.ResidentId}&episodioAnteriorId={s.EventId}");
        Assert.Contains("data-episodio-origen-perdido", form);
        Assert.DoesNotContain("name=\"EpisodioAnteriorId\"", form);
    }

    [Fact]
    public async Task ElEpisodioNuevoQueMedicinaNoVe_EnElAnteriorSoloSeDiceQueExiste()
    {
        // Lo llevó Medicina y Enfermería registra la otra urgencia sin escalarla.
        var s = await SeedReferredAsync("Medicina", "Residente Nuevo Oculto");
        await s.RegisterAsync(s.Nurse);
        await RegisterFromAsync(s, s.Nurse, "Enfermeria", "Otra caída esta noche.");
        var next = await LatestEventAsync(s);

        foreach (var url in new[] { s.DetailUrl, $"/Medicina/LineaTemporal?residenteId={s.ResidentId}" })
        {
            var page = await PageAsync(s.Doctor, url);
            Assert.Contains(EmergencyReturnDisplay.HiddenLink, page);
            Assert.DoesNotContain(next.ToString(), page);
            Assert.DoesNotContain("Otra caída esta noche.", page);
            Assert.DoesNotContain("Episodio nuevo registrado desde este el", page);
            Assert.DoesNotContain("Desde este se registró otro el", page);
        }
    }

    [Fact]
    public async Task SiFallece_LoDelEpisodioAnteriorNoSeEnseñaComoPendiente_YLaMarcaSePuedeAnular()
    {
        var (s, query) = await SeedIndicationToMarkAsync("Residente Enlace Fallecido");
        await s.SendAsync(s.Nurse, "RealizadaEnHospital", Marked(query), query);
        await s.SendAsync(s.Nurse, "Pendiente", new()
        {
            ["Form.QueFalta"] = "Conseguir el informe.", ["Form.Responsable"] = "Enfermeria", ["Form.FechaPrevista"] = CenterTime.Today.ToString("yyyy-MM-dd"),
        });
        await RegisterFromAsync(s, s.Nurse, "Enfermeria", "Otra caída esta noche.");
        var next = s with { EventId = await LatestEventAsync(s) };
        Assert.Contains("Lo que sigue pendiente en ese episodio", await PageAsync(s.Nurse, next.DetailUrlFor("Enfermeria")));
        var admin = await LoginAsync(factory, s.Seed.Admin);
        await PostAsync(admin, "/Administracion/DarDeBaja", $"/Administracion/DarDeBaja?residenteId={s.ResidentId}", new()
        {
            ["Form.ResidenteId"] = s.ResidentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Motivo"] = "Fallecimiento",
        });
        Assert.Equal("CERRADO", await s.StateAsync());

        var detail = await PageAsync(s.Nurse, next.DetailUrlFor("Enfermeria"));
        Assert.Contains("Quedó sin resolver al cerrar ese episodio", detail);
        Assert.Contains("Pendiente de la vuelta: Conseguir el informe.", detail);
        Assert.DoesNotContain("Lo que sigue pendiente en ese episodio", detail);
        var voided = await s.SendAsync(s.Nurse, "AnularRealizada", new() { ["Form.IndicacionId"] = query[^36..] }, query);
        Assert.Contains($">{MedicalIndicationDisplay.HospitalMarkVoided}</span>", voided);
        Assert.Contains("Marca anulada por ti el", voided);
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task SiSeAnulaLaVueltaMientrasSeEscribe_NoSeGuardaConEnlace_LoEscritoSigueYSePuedeGuardarSinEl(string area)
    {
        var s = await SeedReferredAsync(area, $"Residente Enlace Perdido {area}");
        var detail = await s.RegisterAsync(s.Lead);
        var url = $"/{area}/RegistrarEvento?residenteId={s.ResidentId}&episodioAnteriorId={s.EventId}";
        var page = await s.Lead.GetStringAsync(url);
        var returnId = Regex.Match(detail, "/VueltaUrgencias/Corregir\\?eventoId=[0-9a-f-]{36}&registroId=([0-9a-f-]{36})").Groups[1].Value;
        await s.SendAsync(s.Lead, "Anular", new()
        {
            ["Form.Clase"] = "Vuelta", ["Form.RegistroId"] = returnId, ["Form.Motivo"] = "TodaviaNoHabiaVuelto", ["Form.AnularResto"] = "true",
        }, $"&clase=Vuelta&registroId={returnId}");
        Dictionary<string, string> Fields() => new()
        {
            ["ResidenteId"] = s.ResidentId, ["OperacionId"] = ExtractValue(page, "OperacionId"), ["Observacion"] = "Lo que he escrito yo.", ["Clasificacion"] = "Prioritario",
        };
        var linked = Fields();
        linked["EpisodioAnteriorId"] = s.EventId.ToString();

        var refused = await SendEventAsync(s.Lead, area, url, linked);

        Assert.Contains("ya no se puede enlazar con el episodio del que venías", refused);
        Assert.Contains("Lo que he escrito yo.", refused);
        Assert.DoesNotContain("name=\"EpisodioAnteriorId\"", refused);
        Assert.Equal(s.EventId, await LatestEventAsync(s));
        await SendEventAsync(s.Lead, area, url, Fields());
        Assert.NotEqual(s.EventId, await LatestEventAsync(s));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.episodios_enlazados WHERE evento_anterior_id = @EventId", new { s.EventId }));
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task SiNoSePuedeLeerSiHayOtroEpisodio_ElDetalleLoDice(string area)
    {
        var s = await SeedReferredAsync("Medicina", "Residente Enlace Sin Leer");
        var failing = await LoginAsync(Failing(services =>
            FailMethod<IChangeInboxDirectory>(services, nameof(IChangeInboxDirectory.FindLinkedEventsAsync))), area == "Medicina" ? s.Seed.Doctor : s.Seed.Nurse);

        var unread = await PageAsync(failing, s.DetailUrlFor(area));

        Assert.Contains("No se ha podido cargar si este episodio está enlazado con otro. Vuelve a intentarlo.", unread);
        // Y al registrar otro, si no se puede leer el anterior, avisa de que irá sin enlace.
        Assert.DoesNotContain("data-enlaces-sin-leer", await PageAsync(s.Lead, s.DetailUrl));
        var noEvent = await LoginAsync(Failing(services => FailMethod<IChangeInboxDirectory>(services, nameof(IChangeInboxDirectory.FindAsync))), s.Seed.Nurse);
        await s.RegisterAsync(s.Nurse);
        var form = await PageAsync(noEvent, $"/Enfermeria/RegistrarEvento?residenteId={s.ResidentId}&episodioAnteriorId={s.EventId}");
        Assert.Contains("data-episodio-origen-perdido", form);
        Assert.Contains("no se ha podido leer", form);
    }

    private WebApplicationFactory<Program> Failing(Action<IServiceCollection> services) => factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services));
}
