using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ResidApp.IA;
using ResidApp.Web.Models;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// Las respuestas con IA de «Pregunta a ResidApp» (ADR 0023). Dos llamadas a Mistral, y seis como mucho si hay que corregir y volver a buscar: en la primera, el modelo pequeño elige, de la lista de fichas de la
/// Guía y de la de apartados del Manual, «Flujo de trabajo» y «Acceso y sesión» (<see cref="DocumentosUsuario"/>), lo que hay que leer; en la segunda, el grande redacta la respuesta
/// con esas fichas y esos apartados enteros, las fichas que encuentra el buscador, los resúmenes de los perfiles y el glosario. Si con eso no se contesta la pregunta, se elige
/// otra vez, entre lo que queda por leer, antes de decir que no está. A Mistral solo van la pregunta y textos de esos documentos: nada del catálogo de los documentos de CJ, ni de
/// sus respuestas, ni la etiqueta, ni la IP.
/// Lo que lee el modelo va con las líneas numeradas, y cada frase dice en qué líneas se apoya. Aquí se comprueba que esas líneas existen, que las cifras de la frase están en
/// ellas (no basta con que estén en la pregunta: «sí, tienes 48 horas») y que lo que nombra en negrita o entre comillas (un botón, una pantalla) está en lo leído. Si algo falla,
/// no se quita la frase (podría dejar unos pasos a medias): se descarta la respuesta entera. Las fichas y los apartados que se enseñan debajo salen de esas líneas, no de lo que
/// diga el modelo. Eso no demuestra que la frase entienda bien sus líneas: por eso se enseñan. No guarda ni registra nada de lo que se pregunta o se contesta.
/// </summary>
public sealed partial class RespondedorIa(GuiaCatalogo guia, BuscadorGuia buscador, DocumentosUsuario documentos)
{
    public const string Elegir = "pregunta-elegir";
    public const string Responder = "pregunta-responder";

    /// <summary>Las fichas que se leen, como mucho, para redactar una respuesta.</summary>
    public const int MaximoFichas = 8;

    /// <summary>Los apartados de los otros documentos que se leen, como mucho, y los caracteres que pueden sumar: los hay de 21.000, y cada uno se paga.</summary>
    public const int MaximoApartados = 3;
    public const int MaximoCaracteres = 24000;

    private const string Corregir =
        "\n\n(Nota del programa, no de la persona: tu respuesta anterior se ha descartado entera. Contesta otra vez, con todas sus frases, y corrige o deja fuera lo que falla:)\n";

    /// <summary>La respuesta, con las fichas y los apartados en los que se apoya. Si no está <paramref name="Encontrada"/>, la documentación no la contesta y el texto va vacío.</summary>
    public sealed record Respuesta(bool Encontrada, string Texto, IReadOnlyList<BuscadorGuia.Entrada> Fichas, IReadOnlyList<Cita> Citas);

    /// <summary>Lo que se cita de un apartado: es largo, así que se enseñan solo sus líneas.</summary>
    public sealed record Cita(DocumentosUsuario.Apartado Apartado, IReadOnlyList<string> Lineas);

    /// <summary>Lo que ha elegido el modelo para leer. Lo que añade el buscador no va aquí.</summary>
    public sealed record Elegidas(IReadOnlyList<BuscadorGuia.Entrada> Fichas, IReadOnlyList<DocumentosUsuario.Apartado> Apartados);

    private sealed record Eleccion(IReadOnlyList<string?>? Fichas, IReadOnlyList<string?>? Apartados);

    private sealed record Redaccion(bool? Encontrada, IReadOnlyList<Frase?>? Frases, bool Completa);

    private sealed record Frase(string? Texto, IReadOnlyList<int>? Lineas);

    /// <summary>
    /// Contesta la pregunta. <see cref="InvalidOperationException"/> si Mistral falla, si su respuesta no vale o si no se han podido leer los documentos. Con
    /// <paramref name="alElegir"/>, avisa de lo que ha elegido el modelo antes de redactar, que es lo que tarda: una vez por vuelta, y ninguna si no elige nada.
    /// </summary>
    public async Task<Respuesta> ResponderAsync(PreguntaTexto ia, string pregunta, Func<Elegidas, Task>? alElegir, CancellationToken ct)
    {
        var todos = await documentos.ApartadosAsync();
        var leido = new List<string>();
        for (var vuelta = 1; vuelta <= 2; vuelta++)
        {
            var nota = leido.Count == 0 ? "" : $"\n\n(Nota del programa, no de la persona: esto ya se ha leído y no contesta la pregunta. Elige lo que quede por leer: {string.Join(", ", leido)}.)";
            var eleccion = await ia.PedirAsync<Eleccion>(Elegir, Listas(guia, todos), pregunta + nota, EsquemaElegir(guia, todos, leido), redacta: false, ct);
            // Un código que no existe no estropea nada aquí: solo elige qué se lee después.
            var elegidas = (eleccion.Fichas ?? []).Select(c => buscador.Ficha(c ?? "")).OfType<BuscadorGuia.Entrada>().ToList();
            var fichas = elegidas.Concat(buscador.Buscar(pregunta).Fichas).Distinct().Where(f => !leido.Contains(f.Ficha.Codigo)).Take(MaximoFichas).ToList();
            var apartados = new List<DocumentosUsuario.Apartado>();
            foreach (var apartado in (eleccion.Apartados ?? []).Select(c => todos.FirstOrDefault(a => a.Codigo == c)).OfType<DocumentosUsuario.Apartado>().Distinct())
            {
                if (!leido.Contains(apartado.Codigo) && apartados.Count < MaximoApartados && apartados.Sum(a => a.Largo) + apartado.Largo <= MaximoCaracteres)
                {
                    apartados.Add(apartado);
                }
            }

            if (leido.Count > 0 && fichas.Count + apartados.Count == 0)
            {
                break; // no queda nada por leer
            }

            var aviso = new Elegidas([.. fichas.Intersect(elegidas)], apartados);
            if (alElegir is not null && aviso.Fichas.Count + aviso.Apartados.Count > 0)
            {
                await alElegir(aviso);
            }

            var respuesta = await RedactarAsync(ia, pregunta, fichas, apartados, ct);
            // Si no ha elegido nada, la pregunta no trata de ResidApp: buscar otra vez no la contestaría.
            if (respuesta.Encontrada || (eleccion.Fichas ?? []).Count + (eleccion.Apartados ?? []).Count == 0)
            {
                return respuesta;
            }

            leido.AddRange(fichas.Select(f => f.Ficha.Codigo).Concat(apartados.Select(a => a.Codigo)));
        }

        return new Respuesta(false, "", [], []);
    }

    private async Task<Respuesta> RedactarAsync(PreguntaTexto ia, string pregunta, List<BuscadorGuia.Entrada> fichas, List<DocumentosUsuario.Apartado> apartados, CancellationToken ct)
    {
        var material = new Material();
        General(material, guia);
        material.Titulo("# Fichas");
        fichas.ForEach(f => Entera(material, f));
        apartados.ForEach(a => Entero(material, a));

        // Dos intentos: si el primero no vale, se le dice por qué (son frases suyas, no de quien pregunta). Si el segundo tampoco, no hay respuesta.
        var nota = "";
        for (var intento = 1; intento <= 2; intento++)
        {
            var redaccion = await ia.PedirAsync<Redaccion>(Responder, material.ToString(), pregunta + nota, EsquemaResponder(), redacta: true, ct);
            if (redaccion.Encontrada == false)
            {
                return new Respuesta(false, "", [], []);
            }

            var frases = redaccion.Frases ?? [];
            var malas = frases.Select(f => (f?.Texto, Defecto: Defecto(f, material))).Where(f => f.Defecto is not null).ToList();
            if (redaccion.Encontrada == true && frases.Count > 0 && malas.Count == 0)
            {
                // Una línea de los resúmenes o del glosario no es de ninguna ficha ni de ningún apartado.
                var usadas = frases.SelectMany(f => f!.Lineas!).Distinct().Select(n => material.Lineas[n - 1]).ToList();
                var texto = string.Join("\n", frases.Select(f => f!.Texto!.Trim()));
                return new Respuesta(true, redaccion.Completa ? texto : texto + "\nLa documentación no explica todo lo que preguntas.",
                    [.. usadas.Select(l => l.Fuente).OfType<BuscadorGuia.Entrada>().Distinct()],
                    [.. usadas.Where(l => l.Fuente is DocumentosUsuario.Apartado).GroupBy(l => (DocumentosUsuario.Apartado)l.Fuente!, l => l.Texto).Select(g => new Cita(g.Key, [.. g]))]);
            }

            nota = Corregir + (malas.Count == 0 ? "- Estaba vacía.\n" : string.Concat(malas.Select(f => $"- «{f.Texto}»: {f.Defecto}.\n")));
        }

        throw new InvalidOperationException("La respuesta de la IA no vale: está vacía o dice algo sin respaldo en la documentación.");
    }

    /// <summary>
    /// Por qué no vale una frase, o nada si vale: sus líneas existen, sus cifras están en ellas y lo que nombra está en lo leído. El número de un paso no es una cifra, ni en la
    /// frase ni en la línea.
    /// </summary>
    private static string? Defecto(Frase? frase, Material material)
    {
        if (string.IsNullOrWhiteSpace(frase?.Texto) || frase.Lineas is not { Count: > 0 } lineas || lineas.Any(n => n < 1 || n > material.Lineas.Count))
        {
            return "no tiene texto, no cita ninguna línea o cita una que no existe";
        }

        var citado = Llano(string.Join(" ", lineas.Select(n => NumeroDePaso().Replace(material.Lineas[n - 1].Texto, ""))));
        if (Cifra().Matches(NumeroDePaso().Replace(frase.Texto, "")).FirstOrDefault(m => !citado.Contains(Llano(m.Value), StringComparison.Ordinal)) is { } cifra)
        {
            return $"«{cifra.Value}» no está en sus líneas; si solo está en la pregunta, no la repitas";
        }

        if (Nombre().Matches(frase.Texto).FirstOrDefault(m => !material.Llano.Contains(Llano(m.Value), StringComparison.Ordinal)) is { } nombre)
        {
            return $"{nombre.Value} no está en la documentación";
        }

        // Una marca sin su pareja, o de otra clase (la página también pinta la *cursiva* y el `código`), deja un nombre sin comprobar.
        return Nombre().Replace(frase.Texto, "").IndexOfAny(['*', '`', '«', '»']) >= 0 ? "tiene unos asteriscos o unas comillas sin cerrar, o una marca que no es **negrita**" : null;
    }

    /// <summary>Solo las palabras, en minúsculas, con un espacio entre ellas y en los extremos: sin marcas ni puntuación, y «alta» no está en «faltan».</summary>
    private static string Llano(string texto) => $" {NoPalabra().Replace(texto, " ").Trim().ToLowerInvariant()} ";

    /// <summary>Lo que la frase nombra: en **negrita** o entre comillas. Cada marca se cierra con la suya: la Guía escribe nombres como **Activar «Cómo vuelve»**.</summary>
    [GeneratedRegex(@"\*\*.+?\*\*|«[^«»]+»|[""“][^""“”]+[""”]")]
    private static partial Regex Nombre();

    /// <summary>Una cifra entera («3.000», «19:00»), o un plazo o una medida en letra («treinta días»). Un número en letra suelto no se mira: «las dos pantallas» no es un dato.</summary>
    [GeneratedRegex(@"\d+(?:[.,:]\d+)*|\b(?:dos|tres|cuatro|cinco|seis|siete|ocho|nueve|diez|once|doce|trece|catorce|quince|dieci\w+|veint\w+|treinta|cuarenta|cincuenta|sesenta|setenta|ochenta|noventa|cien)(?: y \w+)? (?:segundos|minutos|horas|días|semanas|meses|años|veces|grados|por ciento)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Cifra();

    [GeneratedRegex(@"^\s*(?:Paso )?\d+[.)]\s")]
    private static partial Regex NumeroDePaso();

    [GeneratedRegex(@"[^\p{L}\p{N}]+")]
    private static partial Regex NoPalabra();

    /// <summary>
    /// Con los códigos que quedan por leer como única opción: sin eso, el modelo pequeño copia la línea entera, pone un código en la lista de los otros o, la segunda vez, repite los
    /// que ya se han leído.
    /// </summary>
    private static JsonObject EsquemaElegir(GuiaCatalogo guia, IReadOnlyList<DocumentosUsuario.Apartado> apartados, IReadOnlyList<string> leido) => Esquema(
        ("fichas", Varios(UnoDe(Fichas(guia).Select(f => f.Ficha.Codigo).Except(leido)))), ("apartados", Varios(UnoDe(apartados.Select(a => a.Codigo).Except(leido)))));

    private static JsonObject UnoDe(IEnumerable<string> valores) => new() { ["type"] = "string", ["enum"] = new JsonArray([.. valores.Select(v => (JsonNode)v)]) };

    private static JsonObject EsquemaResponder() => Esquema(
        ("encontrada", Tipo("boolean")), ("frases", Varios(Esquema(("texto", Tipo("string")), ("lineas", Varios(Tipo("integer")))))), ("completa", Tipo("boolean")));

    private static JsonObject Tipo(string tipo) => new() { ["type"] = tipo };

    private static JsonObject Varios(JsonObject elemento) => new() { ["type"] = "array", ["items"] = elemento };

    private static JsonObject Esquema(params (string Nombre, JsonObject Tipo)[] campos) => new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["properties"] = new JsonObject(campos.Select(c => new KeyValuePair<string, JsonNode?>(c.Nombre, c.Tipo))),
        ["required"] = new JsonArray([.. campos.Select(c => (JsonNode)c.Nombre)]),
    };

    /// <summary>Lo que se lee para cualquier pregunta: las reglas generales, cuántos perfiles hay y cuáles son, el resumen de cada uno y el glosario.</summary>
    private static void General(Material material, GuiaCatalogo guia)
    {
        material.Titulo("# Reglas generales");
        material.Linea("ResidApp es una aplicación para residencias de mayores y centros de día.");
        material.Linea("El equipo asistencial registra en ella lo que pasa con cada residente y lo que decide, y la familia lee en su portal lo que el centro publica.");
        material.Linea("ResidApp no da consejo clínico ni diagnostica: eso lo decide el equipo asistencial.");
        material.Titulo("# Resúmenes de los perfiles");
        material.Linea($"ResidApp tiene {guia.Perfiles.Count} perfiles: {string.Join(", ", guia.Perfiles.Select(p => p.Titulo))}.");
        foreach (var perfil in guia.Perfiles)
        {
            material.Titulo($"## {perfil.Titulo}{(perfil.NombreEnPantalla is { } nombre ? $" (en pantalla, «{nombre}»)" : "")}");
            material.Linea(perfil.Proposito);
            Puntos(material, $"Rutina de {perfil.Titulo}", perfil.Rutina ?? []);
            Puntos(material, $"{perfil.Titulo} puede hacer siempre", perfil.Siempre);
            Puntos(material, $"{perfil.Titulo} puede hacer solo con un permiso", perfil.ConPermiso);
            Puntos(material, $"{perfil.Titulo} no puede hacer nunca", perfil.Nunca);
            Puntos(material, $"{perfil.Titulo} depende del trabajo de", perfil.DependeDe);
            Puntos(material, $"{perfil.Titulo} entrega trabajo a", perfil.EntregaA);
        }

        Puntos(material, "# Glosario", [.. (guia.Glosario?.Terminos ?? []).Select(t => $"{t.Termino}: {t.Significa}")]);
    }

    private static string Listas(GuiaCatalogo guia, IReadOnlyList<DocumentosUsuario.Apartado> apartados)
    {
        var texto = new StringBuilder("# Lista de fichas\n\n");
        foreach (var (titulo, ficha) in Fichas(guia))
        {
            texto.Append($"- {ficha.Codigo} ({titulo}): {ficha.Pregunta} [{string.Join(", ", ficha.Palabras)}]\n");
        }

        texto.Append("\n# Lista de apartados\n");
        foreach (var documento in apartados.GroupBy(a => a.Documento))
        {
            texto.Append($"\n## {documento.Key.Titulo}\n");
            foreach (var apartado in documento)
            {
                texto.Append($"- {apartado.Codigo}: {Encabezado(apartado)} [{apartado.Temas}]\n");
            }
        }

        return texto.ToString();
    }

    private static IEnumerable<(string Guia, GuiaFicha Ficha)> Fichas(GuiaCatalogo guia) =>
        (guia.Comun?.Fichas ?? []).Select(f => (GuiaComun.Titulo, f)).Concat(guia.Perfiles.SelectMany(p => p.Fichas.Select(f => (p.Titulo, f))));

    private static string Encabezado(DocumentosUsuario.Apartado apartado) => apartado.Titulo + (apartado.Detalle.Length > 0 ? $" ({apartado.Detalle})" : "");

    private static void Entero(Material material, DocumentosUsuario.Apartado apartado)
    {
        material.Titulo($"## {apartado.Documento.Titulo}: {Encabezado(apartado)}");
        foreach (var trozo in apartado.Trozos)
        {
            if (trozo.EsTitulo)
            {
                material.Titulo("### " + trozo.Texto);
            }
            else
            {
                material.Linea(trozo.Texto, apartado);
            }
        }
    }

    private static void Entera(Material material, BuscadorGuia.Entrada entrada)
    {
        var ficha = entrada.Ficha;
        material.Titulo($"## {ficha.Codigo} ({entrada.Guia}): {ficha.Pregunta}");
        Puntos(material, "Qué se necesita antes", ficha.Antes, entrada);
        Puntos(material, "Quién da el permiso", ficha.Concede is { } concede ? [concede] : [], entrada);
        Puntos(material, "Pasos", [.. ficha.Pasos.Select((p, i) => $"Paso {i + 1}. {p.Texto}")], entrada);
        Puntos(material, "Qué pasa después y a quién le llega", [.. ficha.Despues.Select(d => $"{d.Para}: {d.Texto}")], entrada);
        Puntos(material, "Dudas frecuentes", [.. ficha.Dudas.Select(d => $"{d.P} {d.R}")], entrada);
    }

    private static void Puntos(Material material, string titulo, IReadOnlyList<string> puntos, BuscadorGuia.Entrada? ficha = null)
    {
        if (puntos.Count > 0)
        {
            material.Titulo(titulo + ":");
            foreach (var punto in puntos)
            {
                material.Linea(punto, ficha);
            }
        }
    }

    /// <summary>Lo que lee el modelo: títulos sin número y líneas numeradas desde 1, cada una con la ficha o el apartado del que sale (ninguno, en los resúmenes y el glosario).</summary>
    private sealed class Material
    {
        private readonly StringBuilder _texto = new();
        private string? _llano;

        public List<(string Texto, object? Fuente)> Lineas { get; } = [];

        /// <summary>Todo lo leído, solo con sus palabras.</summary>
        public string Llano => _llano ??= RespondedorIa.Llano(_texto.ToString());

        public void Titulo(string texto) => _texto.Append($"\n{texto}\n");

        public void Linea(string texto, object? fuente = null)
        {
            Lineas.Add((texto, fuente));
            _texto.Append($"[{Lineas.Count}] {texto}\n");
        }

        public override string ToString() => _texto.ToString();
    }
}
