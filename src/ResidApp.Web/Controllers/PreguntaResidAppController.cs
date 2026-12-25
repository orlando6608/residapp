using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using ResidApp.IA;
using ResidApp.Web.Pregunta;

namespace ResidApp.Web.Controllers;

/// <summary>
/// La página y la API de «Pregunta a ResidApp» en Documentos de CJ (/pendientes-cj/pregunta y /pendientes-cj/api/pregunta; ADR 0022). Anónimo como
/// RespuestasCjController: la puerta es la cookie de la clave de CJ, que el middleware de Program.cs exige antes de llegar aquí. Contesta el catálogo cerrado
/// (<see cref="CatalogoDocumentosCj"/>, siempre sin IA) y, si no reconoce la pregunta, la IA a partir de la documentación de uso (<see cref="RespondedorIa"/>, ADR 0023) o, apagada,
/// el buscador (<see cref="BuscadorGuia"/>). Guarda una pregunta solo si quien pregunta da su opinión y el guardado está encendido (<see cref="PreguntasGuardadasStore"/>).
/// El micrófono (<see cref="Voz"/>, paso 3) pasa a texto una pregunta hablada. Los dos tienen su propio cliente de Mistral (<see cref="PreguntaTexto"/> y
/// <see cref="PreguntaVoz"/>), sin usar nada del dictado.
/// Lo que pide la lectura de privacidad y se cumple aquí:
/// - la pregunta y la etiqueta viajan en el cuerpo de un POST, nunca en la dirección (los registros de peticiones de la Web App, si se encendieran, guardarían la dirección y la IP);
/// - todo POST valida el token anti-CSRF, como el resto de la aplicación: por eso la página es una vista del servidor (<see cref="Pagina"/>), que lo lleva dentro, y no un
///   HTML estático de Documentos de CJ (decisión de Orlando, 2026-12-22, tras las alertas de CodeQL). Además lleva la cabecera <see cref="Cabecera"/>, que otra web no
///   puede mandar sin un permiso del navegador que aquí no se concede (y la cookie de la clave es SameSite=Lax);
/// - nada de lo escrito ni la etiqueta se anota en ningún registro, y los mensajes de error no repiten el texto;
/// - las respuestas llevan Cache-Control: no-store.
/// Cuatro interruptores de la Web App, apagados por defecto, uno por cada aceptación escrita de CJ (decisión de Orlando, 2026-12-22): <see cref="GuardarClave"/>,
/// <see cref="AvanceClave"/> (las dos preguntas del avance de CJ), <see cref="MicrofonoClave"/> y <see cref="IaClave"/>. Los cuatro piden además el responsable y su contacto, que dice la primera
/// capa: si falta cualquiera, están apagados (lectura de privacidad del código, apartado 14). El micrófono y la IA piden también la clave de Mistral de la página y un
/// modelo autorizado (<see cref="PreguntaVozOptions.Lista"/> y <see cref="PreguntaTextoOptions.Lista"/>).
/// Listar y quitar lo guardado funcionan siempre, también con el guardado apagado: retirar lo dado debe ser tan fácil como darlo (RGPD, art. 7.3).
/// </summary>
[AllowAnonymous]
[Route("pendientes-cj/api/pregunta")]
[EnableRateLimiting(RateLimitPolicy)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PreguntaResidAppController(
    BuscadorGuia buscador, CatalogoDocumentosCj catalogo, PreguntasGuardadasStore guardadas, IConfiguration configuration, IOptions<PreguntaVozOptions> voz,
    IOptions<PreguntaTextoOptions> redactor) : Controller
{
    public const string RateLimitPolicy = "pregunta-residapp";
    public const string VozRateLimitPolicy = "pregunta-residapp-voz";
    public const string Cabecera = "X-Pregunta-ResidApp";
    public const string GuardarClave = "PendientesCj:Pregunta:GuardarPreguntas";
    public const string AvanceClave = "PendientesCj:Pregunta:AvanceDeCj";
    public const string ResponsableClave = "PendientesCj:Pregunta:Responsable";
    public const string ContactoClave = "PendientesCj:Pregunta:Contacto";
    public const string MicrofonoClave = "PendientesCj:Pregunta:Microfono";
    public const string IaClave = "PendientesCj:Pregunta:RespuestasIa";
    public const string VozPorMinutoClave = "PendientesCj:Pregunta:VozPorMinuto";

    /// <summary>
    /// Lo más que se admite de audio: unos 60 segundos, con holgura para un navegador que no respete la tasa que pide la página (32 kbit/s son unos 240 KB por minuto).
    /// Los 60 segundos los cuenta el navegador; aquí solo se puede limitar el tamaño (lectura del DPO, 15.2, O4).
    /// </summary>
    public const int MaxAudioBytes = 2 * 1024 * 1024;

    private const int MaxBytes = 8 * 1024;
    private const string ConDatos = "parece que hay un DNI o NIE, un teléfono, un correo o un número largo. Quítalo y vuelve a intentarlo.";

    /// <summary>
    /// La página, con el token anti-CSRF dentro. La clave la exige antes el middleware de /pendientes-cj, que sin ella lleva al formulario. Sin límite de peticiones,
    /// como cuando era un HTML estático: el límite frena las preguntas, no las visitas.
    /// </summary>
    [HttpGet("/pendientes-cj/pregunta")]
    [DisableRateLimiting]
    public IActionResult Pagina() => View("Index");

    /// <summary>Lo que la página necesita antes de nada: los interruptores, el responsable (solo con alguno encendido) y el catálogo. No lleva nada de quien pregunta.</summary>
    [HttpGet("estado")]
    public IActionResult Estado()
    {
        var guardar = Encendido(GuardarClave);
        var avance = Encendido(AvanceClave);
        var microfono = MicrofonoEncendido();
        var ia = IaEncendida();
        var (responsable, contacto) = guardar || avance || microfono || ia ? Responsable() : (null, null);
        return Ok(new { guardar, avance, microfono, ia, responsable, contacto, maximo = DatosQueIdentifican.Maximo, catalogo = CatalogoDocumentosCj.Preguntas });
    }

    /// <summary>
    /// Pasa a texto una pregunta hablada: el cuerpo es el audio tal cual (<c>audio/webm</c>, <c>audio/ogg</c> o <c>audio/mp4</c>), sin formulario. Devuelve
    /// <c>{"texto", "largo", "conDatos"}</c>: el texto entero, sin recortar ni quitar nada (ya ha pasado por Mistral; ocultarlo no lo retira de allí), y si pasa de 600
    /// caracteres o parece llevar un dato que identifica (lectura del DPO, 15.6). No busca nada: la página lo pone en el recuadro y se pregunta al pulsar «Preguntar».
    /// Con el micrófono apagado, 404 sin leer el cuerpo. El audio se lee del cuerpo a memoria, como <see cref="LeerAsync"/>, y no se escribe en ningún sitio (nada de
    /// formularios ni de búferes de ASP.NET, que pasan a un fichero temporal al crecer). El tope diario cuenta antes de enviar y no se devuelve si Mistral falla.
    /// </summary>
    [HttpPost("voz")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(VozRateLimitPolicy)]
    public async Task<IActionResult> Voz([FromServices] PreguntaVoz transcriptor, [FromServices] TopeDiarioVoz tope, CancellationToken ct)
    {
        if (!MicrofonoEncendido())
        {
            return NotFound(new { mensaje = "El micrófono no está disponible. Puedes escribir tu pregunta." });
        }

        if (Request.Headers[Cabecera] != "1")
        {
            return StatusCode(StatusCodes.Status403Forbidden);
        }

        // Solo el tipo, sin parámetros (como el códec): la extensión y el tipo que se mandan a Mistral salen de la lista cerrada, no de lo que diga quien llama.
        if (!MediaTypeHeaderValue.TryParse(Request.ContentType, out var tipo) || tipo.MediaType.Value is not { } nombre
            || !PreguntaVoz.Tipos.ContainsKey(nombre))
        {
            return StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        if (Request.ContentLength > MaxAudioBytes)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        using var buffer = new MemoryStream();
        var trozo = new byte[16 * 1024];
        int leidos;
        while ((leidos = await Request.Body.ReadAsync(trozo, ct)) > 0)
        {
            if (buffer.Length + leidos > MaxAudioBytes)
            {
                return StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            buffer.Write(trozo, 0, leidos);
        }

        if (buffer.Length == 0)
        {
            return BadRequest();
        }

        if (!tope.Reservar())
        {
            return StatusCode(StatusCodes.Status429TooManyRequests,
                new { mensaje = "Hoy ya se han hecho todas las preguntas habladas que admite el servicio. Escribe tu pregunta o vuelve a intentarlo mañana." });
        }

        string texto;
        try
        {
            texto = await transcriptor.TranscribirAsync(buffer.ToArray(), nombre, ct);
        }
        catch (InvalidOperationException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { mensaje = "No se ha podido pasar a texto lo que has dicho. Vuelve a intentarlo o escribe tu pregunta." });
        }

        return Ok(new { texto, largo = texto.Length > DatosQueIdentifican.Maximo, conDatos = DatosQueIdentifican.Contiene(texto) });
    }

    /// <summary>
    /// Contesta <c>{"texto": "…", "ia": true}</c> (el catálogo si la reconoce; si no, la IA o, con ella apagada, las fichas) o <c>{"catalogo": "queda"}</c>. Sin la etiqueta: para
    /// contestar no hace falta. El orden es una condición del ADR 0023: la comprobación de datos y el catálogo van antes que Mistral. Con «ia», la página dice que ha avisado de
    /// que contesta una IA: una pestaña abierta antes de encenderla decía «sin IA», y lo que se pregunta en ella no va a Mistral. Con «porPartes», la página sabe leer la
    /// respuesta de la IA en varias líneas (<see cref="DeLaIaAsync"/>): una pestaña abierta antes de que existieran la recibe entera, como siempre.
    /// </summary>
    [HttpPost("preguntar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Preguntar([FromServices] RespondedorIa respondedor, [FromServices] PreguntaTexto cliente, [FromServices] TopeIa tope, CancellationToken ct)
    {
        var (cuerpo, error) = await LeerAsync(ct);
        if (cuerpo is null)
        {
            return error!;
        }

        using (cuerpo)
        {
            var raiz = cuerpo.RootElement;
            if (Texto(raiz, "catalogo") is { } codigo)
            {
                return CatalogoDocumentosCj.Pregunta(codigo) is null ? BadRequest() : await DelCatalogoAsync(codigo, ct);
            }

            if (Texto(raiz, "texto") is not { Length: <= DatosQueIdentifican.Maximo } texto)
            {
                return BadRequest();
            }

            var ia = IaEncendida() && Marcado(raiz, "ia");
            if (DatosQueIdentifican.Contiene(texto))
            {
                return UnprocessableEntity(new
                {
                    mensaje = ia
                        ? "No se ha enviado nada a Mistral: parece que hay un dato que identifica a alguien. Quítalo y vuelve a preguntar."
                        : "No se ha buscado nada: " + ConDatos,
                });
            }

            if (CatalogoDocumentosCj.Reconocer(texto) is { } reconocida)
            {
                return await DelCatalogoAsync(reconocida, ct);
            }

            return ia ? await DeLaIaAsync(texto, Marcado(raiz, "porPartes"), respondedor, cliente, tope, ct) : DelBuscador(texto);
        }
    }

    /// <summary>
    /// Las fichas del buscador. Con <paramref name="aviso"/>, la IA no ha contestado y se dice por qué: porque no se le ha podido preguntar o ha fallado (<paramref name="fallo"/>)
    /// o porque no lo ha encontrado, y entonces solo se enseñan si encajan. Sin ninguna ficha, el aviso no las anuncia.
    /// </summary>
    private OkObjectResult DelBuscador(string texto, string? aviso = null, bool fallo = false)
    {
        var resultado = buscador.Buscar(texto);
        var fichas = aviso is null || fallo || resultado.Encaja ? resultado.Fichas : [];
        if (aviso is not null && fichas.Count > 0)
        {
            aviso += resultado.Encaja ? " Estas son las fichas del buscador." : " Esto es lo más parecido que encuentra el buscador.";
        }

        return Ok(new { tipo = "fichas", aviso, fallo, encaja = resultado.Encaja, fichas = fichas.Select(Ficha) });
    }

    /// <summary>
    /// La respuesta de la IA, marcada como tal (<c>generadoConIa</c>; Reglamento de IA, art. 50.2), con las fichas y los apartados en los que se apoya. Si no se le puede
    /// preguntar, si falla o si no lo encuentra, se dice y contesta el buscador.
    /// Con <paramref name="porPartes"/>, antes de esa respuesta sale lo que ha elegido el modelo pequeño (<c>elegidas</c>), que está en un segundo; redactar tarda unos trece
    /// (ADR 0023, 4). Cada parte es un JSON en su línea, y la respuesta va la última y sin salto de línea: si la conexión se corta antes, la página ve que falta.
    /// </summary>
    private async Task<IActionResult> DeLaIaAsync(string texto, bool porPartes, RespondedorIa respondedor, PreguntaTexto cliente, TopeIa tope, CancellationToken ct)
    {
        if (tope.Reservar(HttpContext.Connection.RemoteIpAddress?.ToString() ?? "sin-ip") is { } lleno)
        {
            return DelBuscador(texto, lleno, fallo: true);
        }

        var resultado = await RedactadaAsync(texto, porPartes, respondedor, cliente, ct);
        if (!Response.HasStarted)
        {
            return resultado;
        }

        await Response.Body.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(resultado.Value, JsonSerializerOptions.Web), ct);
        return new EmptyResult();
    }

    private async Task<OkObjectResult> RedactadaAsync(string texto, bool porPartes, RespondedorIa respondedor, PreguntaTexto cliente, CancellationToken ct)
    {
        async Task MandarElegidasAsync(RespondedorIa.Elegidas elegidas)
        {
            if (!Response.HasStarted)
            {
                Response.ContentType = "application/x-ndjson; charset=utf-8";
            }

            var parte = new
            {
                tipo = "elegidas",
                fichas = elegidas.Fichas.Select(Ficha),
                apartados = elegidas.Apartados.Select(a => new { documento = a.Documento.Titulo, titulo = a.Titulo, enlace = a.Enlace }),
            };
            await Response.Body.WriteAsync((byte[])[.. JsonSerializer.SerializeToUtf8Bytes(parte, JsonSerializerOptions.Web), (byte)'\n'], ct);
            await Response.Body.FlushAsync(ct);
        }

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(redactor.Value.TiempoTotalSegundos));
        RespondedorIa.Respuesta respuesta;
        try
        {
            respuesta = await respondedor.ResponderAsync(cliente, texto, porPartes ? MandarElegidasAsync : null, limite.Token);
        }
        catch (Exception ex) when (ex is InvalidOperationException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return DelBuscador(texto, "No se ha podido redactar la respuesta.", fallo: true);
        }

        return respuesta.Encontrada
            ? Ok(new
            {
                tipo = "ia",
                generadoConIa = true,
                respuesta = respuesta.Texto,
                fichas = respuesta.Fichas.Select(Ficha),
                apartados = respuesta.Citas.Select(c => new { documento = c.Apartado.Documento.Titulo, titulo = c.Apartado.Titulo, enlace = c.Apartado.Enlace, lineas = c.Lineas }),
            })
            : DelBuscador(texto, "La IA no ha encontrado la respuesta en la documentación.");
    }

    /// <summary>
    /// Guarda la opinión sobre una respuesta: <c>{"soy", "texto", "catalogo", "fichas", "opinion", "comentario"}</c>. Con el guardado apagado, 409 sin mirar nada más; con un
    /// dato que parece identificar a alguien, 422 sin guardar nada. Solo admite códigos que existen (preguntas del catálogo y fichas de la Guía).
    /// </summary>
    [HttpPost("opinion")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Opinion(CancellationToken ct)
    {
        var (cuerpo, error) = await LeerAsync(ct);
        if (cuerpo is null)
        {
            return error!;
        }

        using (cuerpo)
        {
            if (!Encendido(GuardarClave))
            {
                return Conflict(new { mensaje = "No se ha guardado nada: guardar las preguntas está apagado." });
            }

            var raiz = cuerpo.RootElement;
            var soy = Texto(raiz, "soy");
            var texto = Texto(raiz, "texto");
            var codigo = Texto(raiz, "catalogo");
            var opinion = Texto(raiz, "opinion");
            var comentario = Texto(raiz, "comentario");
            var fichas = Lista(raiz, "fichas");
            if (!PreguntasGuardadasStore.EsEtiqueta(soy) || opinion is not ("sirve" or "no-sirve") || (texto is null && codigo is null)
                || texto?.Length > DatosQueIdentifican.Maximo || comentario?.Length > DatosQueIdentifican.Maximo
                || fichas is null || fichas.Count > BuscadorGuia.Maximo || fichas.Any(f => buscador.Ficha(f) is null)
                || (codigo is not null && (CatalogoDocumentosCj.Pregunta(codigo) is null || fichas.Count > 0)))
            {
                return BadRequest();
            }

            if (DatosQueIdentifican.Contiene(texto) || DatosQueIdentifican.Contiene(comentario))
            {
                return UnprocessableEntity(new { mensaje = "No se ha guardado nada: " + ConDatos });
            }

            try
            {
                var guardada = await guardadas.GuardarAsync(soy!, texto, codigo, fichas, opinion, comentario, ct);
                return StatusCode(StatusCodes.Status201Created, new { id = guardada.Id, fecha = guardada.Fecha });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensaje = "No se ha podido guardar. Vuelve a intentarlo." });
            }
        }
    }

    /// <summary>Las preguntas guardadas con la etiqueta <c>{"soy"}</c>, para poder quitarlas. Funciona aunque el guardado esté apagado.</summary>
    [HttpPost("guardadas")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Guardadas(CancellationToken ct)
    {
        var (cuerpo, error) = await LeerAsync(ct);
        if (cuerpo is null)
        {
            return error!;
        }

        using (cuerpo)
        {
            if (Texto(cuerpo.RootElement, "soy") is not { } soy || !PreguntasGuardadasStore.EsEtiqueta(soy))
            {
                return BadRequest();
            }

            try
            {
                var lista = await guardadas.ListarAsync(soy, ct);
                return Ok(new
                {
                    preguntas = lista.Select(p => new
                    {
                        id = p.Id,
                        fecha = p.Fecha,
                        texto = p.Texto,
                        catalogo = CatalogoDocumentosCj.Pregunta(p.Catalogo)?.Pregunta,
                        fichas = p.Fichas,
                        opinion = p.Opinion,
                        comentario = p.Comentario,
                    }),
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensaje = "No se han podido cargar tus preguntas guardadas. Vuelve a intentarlo." });
            }
        }
    }

    /// <summary>Quita la pregunta <c>{"soy", "id"}</c>: 404 si no está o no es de esa etiqueta.</summary>
    [HttpPost("quitar")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Quitar(CancellationToken ct)
    {
        var (cuerpo, error) = await LeerAsync(ct);
        if (cuerpo is null)
        {
            return error!;
        }

        using (cuerpo)
        {
            var raiz = cuerpo.RootElement;
            if (Texto(raiz, "soy") is not { } soy || !PreguntasGuardadasStore.EsEtiqueta(soy) || Texto(raiz, "id") is not { } id || !PreguntasGuardadasStore.EsId(id))
            {
                return BadRequest();
            }

            return await BorrandoAsync(async () => await guardadas.QuitarAsync(soy, id, ct) ? NoContent() : NotFound());
        }
    }

    /// <summary>Quita todas las preguntas de la etiqueta <c>{"soy"}</c>, sin leerlas: funciona aunque la lista no se pueda cargar.</summary>
    [HttpPost("quitar-todas")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> QuitarTodas(CancellationToken ct)
    {
        var (cuerpo, error) = await LeerAsync(ct);
        if (cuerpo is null)
        {
            return error!;
        }

        using (cuerpo)
        {
            if (Texto(cuerpo.RootElement, "soy") is not { } soy || !PreguntasGuardadasStore.EsEtiqueta(soy))
            {
                return BadRequest();
            }

            return await BorrandoAsync(async () =>
            {
                await guardadas.QuitarTodasAsync(soy, ct);
                return NoContent();
            });
        }
    }

    private async Task<IActionResult> BorrandoAsync(Func<Task<IActionResult>> borrar)
    {
        try
        {
            return await borrar();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensaje = "No se ha podido quitar. Vuelve a intentarlo." });
        }
    }

    private async Task<IActionResult> DelCatalogoAsync(string codigo, CancellationToken ct)
    {
        try
        {
            var respuesta = await catalogo.ResponderAsync(codigo, Encendido(AvanceClave), ct);
            return Ok(new
            {
                tipo = "catalogo",
                codigo = respuesta.Codigo,
                pregunta = respuesta.Pregunta,
                resumen = respuesta.Resumen,
                lineas = respuesta.Lineas,
                espera = respuesta.Espera,
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var mensaje = codigo == CatalogoDocumentosCj.Notas
                ? "No se han podido consultar las notas de ingeniería. Vuelve a intentarlo."
                : "No se ha podido consultar el avance de los documentos. Vuelve a intentarlo.";
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensaje });
        }
    }

    private static object Ficha(BuscadorGuia.Entrada entrada) => new
    {
        codigo = entrada.Ficha.Codigo,
        pregunta = entrada.Ficha.Pregunta,
        guia = entrada.Guia,
        revisadaPara = entrada.RevisadaPara,
        enlace = $"/Guia/{entrada.Slug}#{entrada.Ficha.Codigo}",
        antes = entrada.Ficha.Antes,
        pasos = entrada.Ficha.Pasos.Select(p => p.Texto),
        despues = entrada.Ficha.Despues.Select(d => new { para = d.Para, texto = d.Texto }),
        dudas = entrada.Ficha.Dudas.Select(d => new { p = d.P, r = d.R }),
    };

    /// <summary>
    /// Un interruptor de la Web App: solo «true» lo enciende, y solo si están escritos el responsable y su contacto. Si falta cualquiera o tiene otro valor, está apagado
    /// (falla cerrado).
    /// </summary>
    private bool Encendido(string clave) => bool.TryParse(configuration[clave], out var valor) && valor && Responsable().Responsable is not null;

    /// <summary>El micrófono: su interruptor (con el responsable y su contacto), su clave de Mistral y un modelo autorizado. Si falta cualquiera, está apagado.</summary>
    private bool MicrofonoEncendido() => Encendido(MicrofonoClave) && voz.Value.Lista;

    /// <summary>Las respuestas con IA (ADR 0023): su interruptor (con el responsable y su contacto), la clave de Mistral de la página y un modelo autorizado.</summary>
    private bool IaEncendida() => Encendido(IaClave) && redactor.Value.Lista;

    /// <summary>El responsable y su contacto, los dos o ninguno.</summary>
    private (string? Responsable, string? Contacto) Responsable()
    {
        var responsable = configuration[ResponsableClave]?.Trim();
        var contacto = configuration[ContactoClave]?.Trim();
        return string.IsNullOrEmpty(responsable) || string.IsNullOrEmpty(contacto) ? (null, null) : (responsable, contacto);
    }

    /// <summary>El cuerpo de un POST: con la cabecera propia, JSON, como mucho 8 KB y un objeto. Si no, el error que toca (sin anotar nada: el mensaje de un JSON mal
    /// formado puede citar un trozo de lo escrito).</summary>
    private async Task<(JsonDocument? Cuerpo, IActionResult? Error)> LeerAsync(CancellationToken ct)
    {
        if (Request.Headers[Cabecera] != "1")
        {
            return (null, StatusCode(StatusCodes.Status403Forbidden));
        }

        if (!Request.HasJsonContentType())
        {
            return (null, StatusCode(StatusCodes.Status415UnsupportedMediaType));
        }

        using var buffer = new MemoryStream();
        var trozo = new byte[4096];
        int leidos;
        while ((leidos = await Request.Body.ReadAsync(trozo, ct)) > 0)
        {
            if (buffer.Length + leidos > MaxBytes)
            {
                return (null, StatusCode(StatusCodes.Status413PayloadTooLarge));
            }

            buffer.Write(trozo, 0, leidos);
        }

        try
        {
            var cuerpo = JsonDocument.Parse(buffer.ToArray());
            if (cuerpo.RootElement.ValueKind == JsonValueKind.Object)
            {
                return (cuerpo, null);
            }

            cuerpo.Dispose();
        }
        catch (JsonException)
        {
        }

        return (null, BadRequest());
    }

    /// <summary>Si está y es <c>true</c>.</summary>
    private static bool Marcado(JsonElement raiz, string nombre) => raiz.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.True;

    /// <summary>Un texto no vacío (sin los espacios de los extremos), o null si falta o no es un texto.</summary>
    private static string? Texto(JsonElement raiz, string nombre) =>
        raiz.TryGetProperty(nombre, out var valor) && valor.ValueKind == JsonValueKind.String && valor.GetString()!.Trim() is { Length: > 0 } texto ? texto : null;

    /// <summary>Una lista de textos (vacía si falta), o null si no es una lista de textos.</summary>
    private static List<string>? Lista(JsonElement raiz, string nombre)
    {
        if (!raiz.TryGetProperty(nombre, out var valor))
        {
            return [];
        }

        if (valor.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var lista = new List<string>();
        foreach (var elemento in valor.EnumerateArray())
        {
            if (elemento.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            lista.Add(elemento.GetString()!);
        }

        return lista;
    }
}
