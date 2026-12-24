using System.Text;
using Microsoft.Extensions.Configuration;
using ResidApp.Web.Models;
using ResidApp.Web.Pregunta;
using ResidApp.Web.Security;
using Xunit;

namespace ResidApp.FunctionalTests;

/// <summary>
/// «Pregunta a ResidApp» (ADR 0022), lo que no necesita el servidor: el buscador sobre la Guía real, las palabras, el reconocimiento del catálogo, la comprobación de datos
/// que identifican, las respuestas del catálogo sobre una carpeta de prueba y el almacén de lo guardado (borrado de verdad y purga a los seis meses).
/// </summary>
public sealed class PreguntaResidAppLogicaTests : IDisposable
{
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "residapp-pregunta-" + Guid.NewGuid().ToString("N"));

    private string Documentos => Path.Combine(_raiz, "documentos");

    private string Respuestas => Path.Combine(_raiz, "respuestas");

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    private static readonly Lazy<BuscadorGuia> Buscador =
        new(() => new BuscadorGuia(GuiaCatalogo.Cargar(Path.Combine(GuiaDerivaTests.Raiz(), "src", "ResidApp.Web", "Guia"))));

    private sealed class Reloj(DateTimeOffset ahora) : TimeProvider
    {
        public DateTimeOffset Ahora { get; set; } = ahora;

        public override DateTimeOffset GetUtcNow() => Ahora;
    }

    /// <summary>Lanza en la primera consulta una cancelación que no viene del apagado, como la de un tiempo de espera agotado, y después da la hora.</summary>
    private sealed class RelojQueSeCuelgaUnaVez(DateTimeOffset ahora) : TimeProvider
    {
        private int _consultas;

        public override DateTimeOffset GetUtcNow() =>
            Interlocked.Increment(ref _consultas) == 1 ? throw new TaskCanceledException("Tiempo de espera agotado") : ahora;
    }

    private RespuestasCjStore Almacen() =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["PendientesCj:CarpetaRespuestas"] = Respuestas }).Build());

    // ---- Palabras y buscador ----

    [Fact]
    public void LasPalabras_SeQuedanEnSuRaiz_SinTildesNiMayusculas()
    {
        Assert.Equal(["como", "derivo", "a", "urgencias"], Palabras.Normalizadas("¿Cómo DERIVO a Urgencias?"));
        Assert.Equal("contrasena", Assert.Single(Palabras.Normalizadas("contraseña")));
        Assert.All(["derivar", "derivo", "derivacion", "derivaciones"], p => Assert.Equal("deriv", Palabras.Raiz(p)));
        Assert.Equal(Palabras.Raiz("registrar"), Palabras.Raiz("registro"));
        Assert.Empty(Palabras.DePregunta("¿Cómo lo veo?"));
    }

    [Theory]
    [InlineData("¿Cómo cambio mi contraseña?", "TOD-05")]
    [InlineData("¿Cómo dicto un cambio por voz?", "AUX-07")]
    [InlineData("¿Cómo derivo a una residente al hospital?", "ENF-13")]
    [InlineData("¿Dónde se fijan los valores normales de la tensión?", "DIR-14")]
    [InlineData("cerrar un evento", "ENF-07")]
    [InlineData("¿Cómo doy de alta a un residente?", "ENF-17")]
    [InlineData("¿Cómo leo la nota «al terminar» de una cita externa?", "MED-18")]
    public void ElBuscador_EncuentraLaFichaQueToca(string pregunta, string codigo)
    {
        var resultado = Buscador.Value.Buscar(pregunta);

        Assert.True(resultado.Encaja);
        Assert.InRange(resultado.Fichas.Count, 1, BuscadorGuia.Maximo);
        Assert.Contains(resultado.Fichas, f => f.Ficha.Codigo == codigo);
    }

    [Theory]
    [InlineData("receta de paella valenciana")]
    [InlineData("¿Qué tengo que hacer?")]
    public void SinNadaQueEncaje_NoDiceQueLoHaEncontrado(string pregunta)
    {
        Assert.False(Buscador.Value.Buscar(pregunta).Encaja);
    }

    [Fact]
    public void ElBuscador_ConoceTodasLasFichas_YNingunaOtra()
    {
        Assert.NotNull(Buscador.Value.Ficha("TOD-05"));
        Assert.NotNull(Buscador.Value.Ficha("MED-03"));
        Assert.Null(Buscador.Value.Ficha("XXX-99"));
    }

    // ---- Catálogo ----

    [Theory]
    [InlineData("¿Qué me queda por contestar?", CatalogoDocumentosCj.Queda)]
    [InlineData("¿Qué me falta por responder?", CatalogoDocumentosCj.Queda)]
    [InlineData("¿Qué respuestas tengo pendientes?", CatalogoDocumentosCj.Queda)]
    [InlineData("¿Dónde hay notas de ingeniería?", CatalogoDocumentosCj.Notas)]
    [InlineData("¿Tengo notas nuevas?", CatalogoDocumentosCj.Notas)]
    [InlineData("¿Hay notas en mis documentos?", CatalogoDocumentosCj.Notas)]
    [InlineData("¿Qué ha contestado CJ?", CatalogoDocumentosCj.Avance)]
    [InlineData("¿Cuánto lleva respondido CJ?", CatalogoDocumentosCj.Avance)]
    [InlineData("¿Cómo registro un cambio?", null)]
    [InlineData("¿Cómo veo los episodios pendientes de una unidad?", null)]
    [InlineData("¿Cómo leo la nota «al terminar» de una cita externa?", null)] // es de la Guía (MED-18), no de las notas de ingeniería
    // Llevan las mismas palabras, pero preguntan por la aplicación: las contesta la IA o el buscador (ADR 0023).
    [InlineData("¿Quién es el responsable de una tarea pendiente?", null)]
    [InlineData("¿Cómo respondo a una propuesta de cita que tengo pendiente?", null)]
    [InlineData("¿Dónde veo las solicitudes de cita pendientes de respuesta?", null)]
    [InlineData("¿Qué pasa si falta el médico responsable?", null)]
    [InlineData("¿Cómo añado una nota nueva a un residente?", null)]
    [InlineData("¿Cómo veo las notas nuevas?", null)]
    [InlineData("¿Quién es el responsable pendiente?", null)]
    // Y estas siguen siendo del catálogo.
    [InlineData("¿Cuántas preguntas me quedan por contestar?", CatalogoDocumentosCj.Queda)]
    [InlineData("¿Qué documentos me faltan por terminar de responder?", CatalogoDocumentosCj.Queda)]
    [InlineData("¿Hay notas nuevas para CJ en el documento de caídas?", CatalogoDocumentosCj.Notas)]
    [InlineData("¿Qué me queda por contestar hoy?", CatalogoDocumentosCj.Queda)]
    [InlineData("¿Qué me queda por contestar, por favor?", CatalogoDocumentosCj.Queda)]
    [InlineData("¿Hay alguna nota de ingeniería nueva?", CatalogoDocumentosCj.Notas)]
    [InlineData("¿Dónde me has dejado notas de ingeniería?", CatalogoDocumentosCj.Notas)]
    public void ElCatalogo_ReconocePreguntasEscritas(string texto, string? codigo)
    {
        Assert.Equal(codigo, CatalogoDocumentosCj.Reconocer(texto));
    }

    private void PrepararDocumentos()
    {
        Directory.CreateDirectory(Documentos);
        Directory.CreateDirectory(Respuestas);
        foreach (var (nombre, titulo) in new[] { ("doc-a", "Documento A"), ("doc-b", "Documento B"), ("doc-c", "Documento C") })
        {
            File.WriteAllText(Path.Combine(Documentos, nombre + ".html"), $"<html><head><title>{titulo}</title></head><body><div class=\"page\" data-doc=\"{nombre}\"></div></body></html>");
        }

        File.WriteAllText(Path.Combine(Documentos, "index.html"), "<html><head><title>Índice</title></head></html>");
        File.WriteAllText(Path.Combine(Documentos, "doc-a.notas.json"), """{"documento": "doc-a", "notas": {"q1": "Una nota", "q2": "Otra nota", "q3": ""}}""");
        File.WriteAllText(Path.Combine(Documentos, "doc-b.notas.json"), """{"documento": "doc-b", "notas": {}}""");
        File.WriteAllText(Path.Combine(Respuestas, "doc-a.respuestas.json"),
            """{"documento": "doc-a", "guardado": "2026-12-21T23:30:00.000Z", "respondidas": 3, "total": 10, "respuestas": {}}""");
        File.WriteAllText(Path.Combine(Respuestas, "doc-b.respuestas.json"), """{"documento": "doc-b", "respondidas": 5, "total": 5, "respuestas": {}}""");
    }

    [Fact]
    public async Task QueMeQueda_ListaLoSinTerminar_ConSuRecuento()
    {
        PrepararDocumentos();

        var respuesta = await new CatalogoDocumentosCj(Almacen(), Documentos).ResponderAsync(CatalogoDocumentosCj.Queda, avanceActivo: true, default);

        Assert.False(respuesta.Espera);
        Assert.Equal("Te quedan 2 documentos por terminar.", respuesta.Resumen);
        Assert.Equal([("Documento A", "3 de 10 contestadas."), ("Documento C", "Sin empezar.")], respuesta.Lineas.Select(l => (l.Titulo, l.Texto)));
        Assert.Equal("/pendientes-cj/doc-a.html", respuesta.Lineas[0].Enlace);
    }

    [Fact]
    public async Task QueHaContestadoCj_DaElRecuento_YElDiaDeMadrid_SinHora()
    {
        PrepararDocumentos();

        var respuesta = await new CatalogoDocumentosCj(Almacen(), Documentos).ResponderAsync(CatalogoDocumentosCj.Avance, avanceActivo: true, default);

        Assert.Equal("CJ ha respondido en 2 de 3 documentos con preguntas.", respuesta.Resumen);
        Assert.Equal(
            [
                "3 de 10 contestadas. Último cambio: 22 de diciembre de 2026.", // 23:30 en UTC ya es el 22 en Madrid
                "5 de 5 contestadas. Sin fecha del último cambio.",
                "Sin empezar.",
            ],
            respuesta.Lineas.Select(l => l.Texto));
        Assert.DoesNotContain(respuesta.Lineas, l => l.Texto.Contains(':') && l.Texto.Contains("23"));
    }

    [Fact]
    public async Task QueHaContestadoCj_UnDocumentoAbiertoSinNadaContestado_NoCuentaComoRespondido()
    {
        PrepararDocumentos();
        File.WriteAllText(Path.Combine(Respuestas, "doc-c.respuestas.json"), """{"documento": "doc-c", "respondidas": 0, "total": 4, "respuestas": {}}""");

        var respuesta = await new CatalogoDocumentosCj(Almacen(), Documentos).ResponderAsync(CatalogoDocumentosCj.Avance, avanceActivo: true, default);

        Assert.Equal("CJ ha respondido en 2 de 3 documentos con preguntas.", respuesta.Resumen);
        Assert.Equal("0 de 4 contestadas. Sin fecha del último cambio.", respuesta.Lineas.Single(l => l.Titulo == "Documento C").Texto);
    }

    [Fact]
    public async Task DondeHayNotas_CuentaSoloLasNotasConTexto()
    {
        PrepararDocumentos();

        var respuesta = await new CatalogoDocumentosCj(Almacen(), Documentos).ResponderAsync(CatalogoDocumentosCj.Notas, avanceActivo: false, default);

        Assert.Equal("Hay notas de ingeniería en 1 documento.", respuesta.Resumen);
        var linea = Assert.Single(respuesta.Lineas);
        Assert.Equal(("Documento A", "2 notas.", false), (linea.Titulo, linea.Texto, linea.Fallo));
    }

    [Theory]
    [InlineData(CatalogoDocumentosCj.Queda)]
    [InlineData(CatalogoDocumentosCj.Avance)]
    public async Task ConElAvanceApagado_NoSeLeeNada_NiSeDaNingunaCifra(string codigo)
    {
        // Ni siquiera existe la carpeta: si se leyera algo, fallaría.
        var respuesta = await new CatalogoDocumentosCj(Almacen(), Path.Combine(_raiz, "no-existe")).ResponderAsync(codigo, avanceActivo: false, default);

        Assert.True(respuesta.Espera);
        Assert.Equal(CatalogoDocumentosCj.EsperaAceptacion, respuesta.Resumen);
        Assert.Empty(respuesta.Lineas);
        Assert.DoesNotMatch("[0-9]", respuesta.Resumen);
    }

    [Theory]
    [InlineData(CatalogoDocumentosCj.Queda)]
    [InlineData(CatalogoDocumentosCj.Avance)]
    [InlineData(CatalogoDocumentosCj.Notas)]
    public async Task SinLaCarpetaDeLosDocumentos_NoContestaComoSiNoHubieraNada(string codigo)
    {
        var catalogo = new CatalogoDocumentosCj(Almacen(), Path.Combine(_raiz, "no-existe"));

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() => catalogo.ResponderAsync(codigo, avanceActivo: true, default));
    }

    [Fact]
    public async Task UnasRespuestasIlegibles_SeDicen_NoSeCallan()
    {
        PrepararDocumentos();
        File.WriteAllText(Path.Combine(Respuestas, "doc-a.respuestas.json"), "{ esto no es JSON");

        var catalogo = new CatalogoDocumentosCj(Almacen(), Documentos);
        var queda = await catalogo.ResponderAsync(CatalogoDocumentosCj.Queda, avanceActivo: true, default);
        var avance = await catalogo.ResponderAsync(CatalogoDocumentosCj.Avance, avanceActivo: true, default);

        foreach (var respuesta in new[] { queda, avance })
        {
            var linea = Assert.Single(respuesta.Lineas, l => l.Titulo == "Documento A");
            Assert.True(linea.Fallo);
            Assert.Equal("No se ha podido leer su avance. Vuelve a intentarlo.", linea.Texto);
            Assert.EndsWith("No se ha podido leer el avance de 1 documento. Vuelve a intentarlo.", respuesta.Resumen);
        }

        Assert.StartsWith("Te queda 1 documento por terminar.", queda.Resumen);
        Assert.StartsWith("CJ ha respondido en 1 de los 2 documentos que se han podido leer.", avance.Resumen);
    }

    [Fact]
    public async Task UnasNotasIlegibles_SeDicen_NoSeCallan()
    {
        PrepararDocumentos();
        File.WriteAllText(Path.Combine(Documentos, "doc-a.notas.json"), "{ roto");

        var respuesta = await new CatalogoDocumentosCj(Almacen(), Documentos).ResponderAsync(CatalogoDocumentosCj.Notas, avanceActivo: false, default);

        var linea = Assert.Single(respuesta.Lineas);
        Assert.True(linea.Fallo);
        Assert.Equal("No se han podido leer las notas de 1 documento. Vuelve a intentarlo.", respuesta.Resumen);
    }

    // ---- Datos que identifican ----

    [Theory]
    [InlineData("su DNI es 12345678Z")]
    [InlineData("el NIE X1234567L")]
    [InlineData("12.345.678-Z")]
    [InlineData("llama al 600 123 456")]
    [InlineData("llama al 600-12-34-56")]
    [InlineData("+34 600123456")]
    [InlineData("escribe a alguien@ejemplo.es")]
    [InlineData("historia 123456")]
    [InlineData("Seguridad Social 28/1234567/89")]
    [InlineData("DNI 12 345 678 Z")]
    [InlineData("DNI 12-345-678-Z")]
    [InlineData("llama al 600\u00A0123\u00A0456")] // espacios duros, como al pegar desde un móvil
    [InlineData("llama al 600–123–456")]
    [InlineData("llama al 600/123/456")]
    [InlineData("llama al 600\t123\t456")]
    public void LaComprobacion_VeDatosQueIdentifican(string texto)
    {
        Assert.True(DatosQueIdentifican.Contiene(texto));
    }

    [Theory]
    [InlineData("una residente con fiebre por la tarde")]
    [InlineData("¿Cómo cambio mi contraseña?")]
    [InlineData("el turno de las 8:00 del 22/12/2026")]
    [InlineData("Me ha servido 2 de 3 fichas")]
    [InlineData(null)]
    public void LaComprobacion_DejaPasarLoQueNoLoParece(string? texto)
    {
        Assert.False(DatosQueIdentifican.Contiene(texto));
    }

    // ---- Almacén de lo guardado ----

    private PreguntasGuardadasStore Guardadas(Reloj reloj) => new(Almacen(), reloj);

    private string Subcarpeta => Path.Combine(Respuestas, PreguntasGuardadasStore.Subcarpeta);

    private static Reloj RelojDel(int anio, int mes, int dia) => new(new DateTimeOffset(anio, mes, dia, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task Guardar_EscribeUnFicheroPorPregunta_SinHora_NiCopiaAnterior()
    {
        var store = Guardadas(RelojDel(2026, 12, 22));

        var guardada = await store.GuardarAsync("cj", "una pregunta de prueba", null, ["TOD-05"], "sirve", "un comentario", default);

        var fichero = Assert.Single(Directory.GetFiles(Subcarpeta));
        Assert.Equal($"2026-12-22_cj_{guardada.Id}.json", Path.GetFileName(fichero));
        Assert.Matches("^[0-9a-f]{32}$", guardada.Id);
        Assert.Equal(new DateTime(2026, 12, 22, 0, 0, 0, DateTimeKind.Utc), File.GetLastWriteTimeUtc(fichero));
        var json = File.ReadAllText(fichero);
        Assert.Contains("\"fecha\":\"2026-12-22\"", json);
        Assert.DoesNotContain("T10:", json);
        Assert.Single(Directory.GetFiles(Respuestas, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Quitar_BorraDeVerdad_YSoloLoDeEsaEtiqueta()
    {
        var store = Guardadas(RelojDel(2026, 12, 22));
        var mia = await store.GuardarAsync("cj", "texto-unico-de-cj", null, [], "sirve", "comentario-unico-de-cj", default);
        await store.GuardarAsync("orlando", "texto de orlando", CatalogoDocumentosCj.Notas, [], "no-sirve", null, default);

        Assert.False(await store.QuitarAsync("orlando", mia.Id, default)); // otra etiqueta: no la toca
        Assert.True(await store.QuitarAsync("cj", mia.Id, default));
        Assert.False(await store.QuitarAsync("cj", mia.Id, default));

        Assert.Empty(await store.ListarAsync("cj", default));
        Assert.Single(await store.ListarAsync("orlando", default));
        foreach (var fichero in Directory.GetFiles(_raiz, "*", SearchOption.AllDirectories))
        {
            var contenido = File.ReadAllText(fichero);
            Assert.DoesNotContain("texto-unico-de-cj", contenido);
            Assert.DoesNotContain("comentario-unico-de-cj", contenido);
        }
    }

    [Fact]
    public async Task QuitarTodas_BorraPorElNombre_AunqueUnFicheroNoSeLeaYLaListaFalle()
    {
        var store = Guardadas(RelojDel(2026, 12, 22));
        var guardada = await store.GuardarAsync("cj", "una", null, [], "sirve", null, default);
        await store.GuardarAsync("orlando", "otra", null, [], "sirve", null, default);
        File.WriteAllText(Path.Combine(Subcarpeta, $"2026-12-22_cj_{guardada.Id}.json"), "{ roto");

        await Assert.ThrowsAnyAsync<System.Text.Json.JsonException>(() => store.ListarAsync("cj", default));
        Assert.Equal(1, await store.QuitarTodasAsync("cj", default));

        Assert.Empty(await store.ListarAsync("cj", default));
        Assert.Single(await store.ListarAsync("orlando", default));
    }

    [Fact]
    public async Task LaPurga_BorraLoDeMasDeSeisMeses_YLoQueNoEsUnaPreguntaGuardada()
    {
        var reloj = RelojDel(2026, 12, 22);
        var store = Guardadas(reloj);
        Directory.CreateDirectory(Subcarpeta);
        var limite = Path.Combine(Subcarpeta, "2026-06-22_cj_" + new string('a', 32) + ".json");
        var caducada = Path.Combine(Subcarpeta, "2026-06-21_cj_" + new string('b', 32) + ".json");
        var temporal = Path.Combine(Subcarpeta, "2026-12-22_cj_" + new string('c', 32) + ".json.tmp");
        var ajena = Path.Combine(Subcarpeta, "otra-cosa.txt");
        foreach (var fichero in new[] { limite, caducada, temporal, ajena })
        {
            File.WriteAllText(fichero, "{}");
        }

        // Con la fecha de modificación de hoy: el plazo cuenta por el día del nombre.
        Assert.Equal(3, await store.PurgarAsync(default));
        Assert.True(File.Exists(limite));

        reloj.Ahora = reloj.Ahora.AddDays(1);
        Assert.Equal(1, await store.PurgarAsync(default));
        Assert.Empty(Directory.GetFiles(Subcarpeta));
    }

    [Fact]
    public async Task Listar_PurgaAntes()
    {
        var store = Guardadas(RelojDel(2026, 12, 22));
        Directory.CreateDirectory(Subcarpeta);
        File.WriteAllText(Path.Combine(Subcarpeta, "2026-01-01_cj_" + new string('d', 32) + ".json"), "{ ni siquiera se lee");

        Assert.Empty(await store.ListarAsync("cj", default));
        Assert.Empty(Directory.GetFiles(Subcarpeta));
    }

    [Fact]
    public async Task Quitar_NoPasaPorLaPurga_AsiUnFicheroAjenoNoLoImpide()
    {
        var store = Guardadas(RelojDel(2026, 12, 22));
        var guardada = await store.GuardarAsync("cj", "una", null, [], "sirve", null, default);
        var ajena = Path.Combine(Subcarpeta, "otra-cosa.txt");
        File.WriteAllText(ajena, "{}");

        Assert.True(await store.QuitarAsync("cj", guardada.Id, default));
        Assert.Equal(0, await store.QuitarTodasAsync("cj", default));
        Assert.True(File.Exists(ajena)); // la purga la borra al listar, al guardar o cada día, no al quitar

        Assert.Empty(await store.ListarAsync("cj", default));
        Assert.False(File.Exists(ajena));
    }

    [Fact]
    public async Task LaPurgaYQuitar_NoTocanNadaFueraDeSuSubcarpeta()
    {
        var store = Guardadas(RelojDel(2026, 12, 22));
        Directory.CreateDirectory(Subcarpeta);
        var deCj = new[] { "doc-a.respuestas.json", "doc-a.respuestas.anterior.json", "aviso-pendiente.json", "avisos-notas.json", "2020-01-01_cj_" + new string('a', 32) + ".json" }
            .Select(nombre => Path.Combine(Respuestas, nombre)).ToList();
        var dentro = Path.Combine(Subcarpeta, "otra-carpeta", "2020-01-01_cj_" + new string('b', 32) + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(dentro)!);
        foreach (var fichero in deCj.Append(dentro))
        {
            File.WriteAllText(fichero, "{}");
        }

        await store.PurgarAsync(default);
        await store.QuitarTodasAsync("cj", default);
        await store.ListarAsync("cj", default);
        await store.GuardarAsync("cj", "una", null, [], "sirve", null, default);

        Assert.All(deCj.Append(dentro), fichero => Assert.True(File.Exists(fichero), fichero));
    }

    [Theory]
    [InlineData("2026-12-21T23:30:00Z", "2026-12-22")] // invierno: Madrid va una hora por delante
    [InlineData("2026-07-01T22:30:00Z", "2026-07-02")] // verano: dos horas
    public async Task Guardar_LlevaElDiaDeMadrid_NoElDeUtc(string ahora, string dia)
    {
        var store = Guardadas(new Reloj(DateTimeOffset.Parse(ahora, System.Globalization.CultureInfo.InvariantCulture)));

        var guardada = await store.GuardarAsync("orlando", "una", null, [], "sirve", null, default);

        Assert.Equal(DateOnly.Parse(dia, System.Globalization.CultureInfo.InvariantCulture), guardada.Fecha);
        Assert.StartsWith(dia + "_orlando_", Path.GetFileName(Assert.Single(Directory.GetFiles(Subcarpeta))));
    }

    [Fact]
    public async Task LaTareaDiaria_BorraLoCaducado_AunqueNadieAbraLaPagina()
    {
        var store = Guardadas(RelojDel(2026, 12, 22));
        Directory.CreateDirectory(Subcarpeta);
        var caducada = Path.Combine(Subcarpeta, "2020-01-01_cj_" + new string('a', 32) + ".json");
        File.WriteAllText(caducada, "{}");
        using var tarea = new PreguntasGuardadasPurgaWorker(
            store, Microsoft.Extensions.Logging.Abstractions.NullLogger<PreguntasGuardadasPurgaWorker>.Instance, TimeSpan.FromHours(1), TimeSpan.Zero);

        await tarea.StartAsync(default);
        for (var i = 0; i < 100 && File.Exists(caducada); i++)
        {
            await Task.Delay(50);
        }

        await tarea.StopAsync(default);
        Assert.False(File.Exists(caducada));
    }

    [Fact]
    public async Task LaTareaDiaria_SigueTrasUnaCancelacionQueNoEsDelApagado()
    {
        // Como las tareas de src/ResidApp.Web/Correo/ (lecciones-tecnicas.md, 2026-12-22): una cancelación que no viene del apagado es una vuelta fallida más. Si saliera
        // de la tarea, .NET pararía la aplicación entera. Aquí la lanza el reloj en la primera vuelta; la segunda borra.
        var store = new PreguntasGuardadasStore(Almacen(), new RelojQueSeCuelgaUnaVez(new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.Zero)));
        Directory.CreateDirectory(Subcarpeta);
        var caducada = Path.Combine(Subcarpeta, "2020-01-01_cj_" + new string('a', 32) + ".json");
        File.WriteAllText(caducada, "{}");
        using var tarea = new PreguntasGuardadasPurgaWorker(
            store, Microsoft.Extensions.Logging.Abstractions.NullLogger<PreguntasGuardadasPurgaWorker>.Instance, TimeSpan.FromMilliseconds(50), TimeSpan.Zero);

        await tarea.StartAsync(default);
        for (var i = 0; i < 100 && File.Exists(caducada); i++)
        {
            await Task.Delay(50);
        }

        Assert.False(tarea.ExecuteTask!.IsCompleted, "La tarea se ha parado: " + tarea.ExecuteTask.Status);
        await tarea.StopAsync(default);
        Assert.False(File.Exists(caducada));
    }

    [Fact]
    public async Task SinNadaGuardado_LaListaEstaVacia_YLaPurgaNoFalla()
    {
        var store = Guardadas(RelojDel(2026, 12, 22));

        Assert.Empty(await store.ListarAsync("cj", default));
        Assert.Equal(0, await store.PurgarAsync(default));
        Assert.Equal(0, await store.QuitarTodasAsync("orlando", default));
    }

    [Theory]
    [InlineData("pregunta-a-residapp")]
    [InlineData("../pregunta-a-residapp/x")]
    public void LaApiDeRespuestas_NoPuedeApuntarALoGuardado(string nombre)
    {
        Assert.False(RespuestasCjStore.IsValidName(nombre));
    }

    [Fact]
    public void LaPaginaPregunta_NoEsUnDocumentoConPreguntasDeCj()
    {
        // Si lo fuera, el aviso por correo a CJ la contaría como documento nuevo y la API de respuestas la aceptaría. Es una vista del servidor (/pendientes-cj/pregunta),
        // no un fichero de esta carpeta: un pregunta.html aquí se serviría aparte, sin el token anti-CSRF que piden sus envíos.
        var carpeta = Path.Combine(GuiaDerivaTests.Raiz(), "docs", "pendientes-cj");

        Assert.False(File.Exists(Path.Combine(carpeta, "pregunta.html")));
        Assert.False(File.Exists(Path.Combine(carpeta, "pregunta.notas.json")));
        Assert.DoesNotContain("pregunta", ResidApp.Web.Correo.AvisoNotasCj.CurrentDocuments(carpeta, []));
        Assert.False(RespuestasCjStore.IsValidName("pregunta"));
    }
}
