using System.Text.RegularExpressions;
using System.Xml.Linq;
using ResidApp.Application.UseCases;

namespace ResidApp.UnitTests;

/// <summary>
/// Quién usa la IA (ADR 0011, 0022 y 0023). La IA vive en su propio proyecto, <c>src/ResidApp.IA</c>, y solo llega a Mistral quien recibe uno de sus dos puertos
/// (<c>ISpeechTranscriber</c>, que pasa el audio a texto con Voxtral, e <c>IStructuredGenerator</c>, que pide a Mistral Small una respuesta con esquema), el
/// propio adaptador o uno de los dos clientes propios de «Pregunta a ResidApp»: el del micrófono (<c>PreguntaVoz</c>, ADR 0022, paso 3) y el de las respuestas a partir
/// de la documentación de uso (<c>PreguntaTexto</c>, ADR 0023). Esta prueba fija quién es, que el proyecto de IA no llega a la base de datos ni a las pantallas y que la ficha de alergias, enfermedades y
/// medicación no llega a la IA (lecturas del DPO de la ficha; apartado 11 de <c>docs/privacidad/antes-de-datos-reales.md</c>). Lee el texto del código, como
/// <see cref="AtajosDeLecturaTests"/>: ve los usos dentro de los métodos, en las vistas y en los prompts, pero no un alias rebuscado ni algo escondido a
/// propósito. Obliga a mirar cada uso nuevo; no demuestra que no lo haya. Tampoco vigila lo que alguien diga en voz alta al dictar (puede nombrar una
/// alergia): ese riesgo es del dictado, no del código.
/// </summary>
public class AislamientoIaTests
{
    private const string Definition = "ResidApp.Application/Ports/IVoiceDictation.cs";
    private const string Dictation = "ResidApp.Application/UseCases/SuggestDailyChangeFromVoice.cs";
    private const string DictationSchema = "ResidApp.Application/UseCases/DailyChangeDictationSchema.cs";
    private const string Adapter = "ResidApp.IA/MistralClient.cs";
    private const string Registration = "ResidApp.Web/Program.cs";
    private const string Sender = "ResidApp.IA/MistralEnvio.cs";
    private const string QuestionVoice = "ResidApp.IA/PreguntaVoz.cs";
    private const string QuestionVoiceOptions = "ResidApp.IA/PreguntaVozOptions.cs";
    private const string QuestionText = "ResidApp.IA/PreguntaTexto.cs";
    private const string QuestionTextOptions = "ResidApp.IA/PreguntaTextoOptions.cs";
    private const string QuestionAnswerer = "ResidApp.Web/Pregunta/RespondedorIa.cs";
    private const string QuestionDocuments = "ResidApp.Web/Pregunta/DocumentosUsuario.cs";
    private const string QuestionPage = "ResidApp.Web/Controllers/PreguntaResidAppController.cs";

    // La ayuda hablada de Auxiliar y Enfermería (ADR 0025, paso 1).
    private const string Transcription = "ResidApp.IA/Transcripcion.cs";
    private const string HelpVoice = "ResidApp.IA/AyudaVoz.cs";
    private const string HelpVoiceOptions = "ResidApp.IA/AyudaVozOptions.cs";
    private const string HelpController = "ResidApp.Web/Controllers/AyudaHabladaController.cs";
    private const string HelpRules = "ResidApp.Web/Pregunta/AyudaHablada.cs";

    /// <summary>Lo que es de la página «Pregunta a ResidApp» y lo que es del dictado: la página no usa nada del dictado (lectura del DPO, 15.2, O3 y cautela 2).</summary>
    private static readonly string[] QuestionFiles =
    [
        QuestionVoice, QuestionVoiceOptions, QuestionPage, "ResidApp.Web/Pregunta/TopeDiarioVoz.cs", "ResidApp.Web/Views/PreguntaResidApp/Index.cshtml",
        QuestionText, QuestionTextOptions, QuestionAnswerer, QuestionDocuments, "ResidApp.Web/Pregunta/TopeDiario.cs", "ResidApp.Web/Pregunta/TopeIa.cs",
    ];

    private static readonly Regex DictationPieces = new(@"\b(?:IaOptions|MistralOptions|MistralClient|ISpeechTranscriber|IStructuredGenerator|SoloUe)\b|IA:Mistral|IA__Mistral");

    /// <summary>Quién puede nombrar cada pieza de la IA fuera de los comentarios. Un uso nuevo necesita antes su caso de uso aprobado (ADR 0011 y 0022) y,
    /// si lo tiene, se añade aquí citando su ADR.</summary>
    private static readonly Dictionary<string, string[]> AllowedUsers = new()
    {
        // Voxtral: el dictado de «Registrar cambio» (ADR 0009). El micrófono de «Pregunta a ResidApp» no pasa por este puerto: tiene su propio cliente (PreguntaVoz).
        ["ISpeechTranscriber"] = [Definition, Dictation, Adapter, Registration],
        // Mistral Small para el dictado. Las respuestas de «Pregunta a ResidApp» no pasan por este puerto: tienen su propio cliente (PreguntaTexto).
        ["IStructuredGenerator"] = [Definition, Dictation, Adapter, Registration],
        // El adaptador solo lo crea el registro de la aplicación: los demás llegan a él por los puertos.
        ["MistralClient"] = [Adapter, Registration],
        // El micrófono de «Pregunta a ResidApp» (ADR 0022, paso 3): su cliente lo crea el registro y solo lo usa la página.
        ["PreguntaVoz"] = [QuestionVoice, Registration, QuestionPage],
        // Sus ajustes (su clave y su modelo), aparte de los del dictado.
        ["PreguntaVozOptions"] = [QuestionVoiceOptions, QuestionVoice, Registration, QuestionPage, HelpVoiceOptions],
        // La ayuda hablada (ADR 0025, paso 1): su cliente lo crea el registro y solo lo usa su controlador. De los ajustes de la página solo toma la dirección europea y los modelos.
        ["AyudaVoz"] = [HelpVoice, Registration, HelpController],
        ["AyudaVozOptions"] = [HelpVoiceOptions, HelpVoice, Registration, HelpController],
        ["Transcripcion"] = [Transcription, QuestionVoice, HelpVoice],
        // Las respuestas de «Pregunta a ResidApp» a partir de la documentación de uso (ADR 0023): su cliente lo crea el registro, y solo lo usan la página y quien redacta.
        ["PreguntaTexto"] = [QuestionText, Registration, QuestionPage, QuestionAnswerer],
        ["PreguntaTextoOptions"] = [QuestionTextOptions, QuestionText, Registration, QuestionPage],
        ["RespondedorIa"] = [QuestionAnswerer, Registration, QuestionPage],
        ["DocumentosUsuario"] = [QuestionDocuments, QuestionAnswerer, Registration],
        // El envío a Mistral que comparten el adaptador del dictado y los clientes de la página, cada uno con su clave y su dirección.
        ["MistralEnvio"] = [Sender, Adapter, Transcription, QuestionText],
    };

    /// <summary>Quién puede usar el espacio de nombres de la IA fuera de su proyecto. Solo para sus ajustes (<c>IaOptions</c>): los puertos los vigila
    /// <see cref="AllowedUsers"/>.</summary>
    private static readonly string[] AllowedNamespaceUsers =
    [
        // La clave del dictado es el interruptor global del módulo DICTADO_VOZ (ADR 0015).
        "ResidApp.Infrastructure/Modules/ModuleOptions.cs",
        // El límite de peticiones del dictado.
        "ResidApp.Web/Controllers/AuxiliarController.Dictado.cs",
        // El micrófono (ADR 0022, paso 3) y las respuestas (ADR 0023) de «Pregunta a ResidApp»: sus clientes y sus ajustes.
        QuestionPage,
        QuestionAnswerer,
        HelpController,
        Registration,
    ];

    /// <summary>Los ficheros que declaran los tipos de la ficha de alergias, enfermedades y medicación.</summary>
    private static readonly string[] HealthBackgroundFiles =
    [
        "ResidApp.Domain/Residents/HealthBackground.cs",
        "ResidApp.Application/Ports/IHealthBackgroundRepository.cs",
        "ResidApp.Application/UseCases/HealthBackgroundApplicationService.cs",
    ];

    private static readonly Regex Declaration = new(@"\b(?:class|record|enum|interface|struct)\s+(?<name>[A-Z]\w*)", RegexOptions.Compiled);
    private static readonly Regex HealthBackgroundWords =
        new("al[eé]rg|medicaci[oó]n|medicament|f[aá]rmac|enfermedad|antecedente", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>El código y las vistas de <c>src</c>, sin lo compilado, leídos una sola vez.</summary>
    private static readonly Lazy<List<(string Relative, string[] Lines)>> SourceFiles = new(() =>
    {
        var src = Src();
        return Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".cs" or ".cshtml")
            .Select(file => (Relative: Relative(src, file), Full: file))
            .Where(item => !IsBuildOutput(item.Relative))
            .Select(item => (Relative: item.Relative, Lines: File.ReadAllLines(item.Full)))
            .ToList();
    });

    [Fact]
    public void SoloElDictadoUsaLosPuertosDeIa_YSoloElRegistroCreaElAdaptador()
    {
        var problems = new List<string>();
        foreach (var (name, allowed) in AllowedUsers)
        {
            var users = FilesMentioning(new Regex($@"\b{name}\b"));
            problems.AddRange(users.Except(allowed).Select(file =>
                $"{file} usa {name}: un uso nuevo de la IA necesita antes su caso de uso aprobado (ADR 0011, 0022 y 0023)."));
            problems.AddRange(allowed.Except(users).Select(file => $"{file} ya no usa {name}: quítalo de la lista de esta prueba."));
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void ElMicrofonoDeLaPregunta_NoUsaNadaDelDictado_NiGuardaElAudioEnUnFichero()
    {
        var problems = QuestionFiles
            .Where(file => SourceFiles.Value.Single(source => source.Relative == file).Lines.Any(line => !IsComment(line) && DictationPieces.IsMatch(line)))
            .Select(file => $"{file} usa una pieza del dictado: la página tiene su propia clave, su dirección europea fija y su cliente.")
            .ToList();

        // El audio se lee del cuerpo a memoria: un formulario o el búfer de ASP.NET pasan a un fichero temporal al crecer (lectura del DPO, 15.2, O4).
        var controller = SourceFiles.Value.Single(source => source.Relative == QuestionPage).Lines;
        problems.AddRange(controller
            .Where(line => !IsComment(line) && Regex.IsMatch(line, @"\bIFormFile\b|\bEnableBuffering\b|\bRequest\.Form\b|\bReadFormAsync\b|\[FromForm\]"))
            .Select(line => $"{QuestionPage} lee el audio de una forma que puede pasar por disco: {line.Trim()}"));

        // La dirección del micrófono es la europea, escrita en el código y no en un ajuste.
        var options = string.Join('\n', SourceFiles.Value.Single(source => source.Relative == QuestionVoiceOptions).Lines);
        if (!options.Contains("public const string Direccion = \"https://api.eu.mistral.ai/\";", StringComparison.Ordinal))
        {
            problems.Add($"{QuestionVoiceOptions} ya no fija la dirección europea en una constante.");
        }

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void LaAyudaHablada_NoUsaNadaDelDictado_NiGuardaElAudio_NiLeeDatosDeResidentes()
    {
        // Sin formularios (pasan por disco), sin auditoría ni registros propios y sin ningún repositorio: el paso 1 no lee datos, tampoco los nombres (ADR 0025).
        var forbidden = new Regex(DictationPieces + @"|\bIFormFile\b|\bEnableBuffering\b|\bRequest\.Form\b|\bReadFormAsync\b|\[FromForm\]|\bILogger\w*|\bI\w+(?:Repository|Directory|Audit)\b|\bPreguntaTexto\b|\bIStructuredGenerator\b");
        var problems = new[] { HelpController, HelpRules }
            .SelectMany(file => SourceFiles.Value.Single(source => source.Relative == file).Lines.Where(line => !IsComment(line) && forbidden.IsMatch(line)).Select(line => $"{file}: {line.Trim()}"));

        Assert.Empty(problems);

        // El audio tampoco toca el disco por el camino: ni en el controlador ni en lo que lo envía.
        var disk = new Regex(@"(?<![\w.])(?:System\.IO\.)?(?:File|FileStream|FileInfo|StreamWriter|Path|Directory)\s*[.(]");
        Assert.Empty(new[] { HelpController, HelpRules, HelpVoice, Transcription, "ResidApp.IA/MistralEnvio.cs" }
            .SelectMany(file => SourceFiles.Value.Single(source => source.Relative == file).Lines.Where(line => !IsComment(line) && disk.IsMatch(line)).Select(line => $"{file}: {line.Trim()}")));
    }

    [Fact]
    public void LasRespuestasDeLaPregunta_SoloSalenDeLaDocumentacionDeUso()
    {
        // Lo que se manda a Mistral se monta en un solo fichero, que no conoce ni el catálogo de los documentos de CJ, ni sus respuestas, ni las preguntas guardadas, ni la
        // petición (la IP, la etiqueta), ni la base de datos (ADR 0023, apartados 3 y 4; lectura del DPO, 17.3, condición 4, y 17.10).
        var answerer = SourceFiles.Value.Single(source => source.Relative == QuestionAnswerer).Lines.Where(line => !IsComment(line)).ToList();
        var forbidden = new Regex(@"\b(?:CatalogoDocumentosCj|RespuestasCj\w*|AvisoNotasCj\w*|AvisoRespuestasCj\w*|PreguntasGuardadas\w*|HttpContext|HttpRequest|IConfiguration|ILogger\w*|I\w+Repository|ResidApp\.(?:Application|Domain|Infrastructure)|Path|Directory)\b|\bFile\.");

        Assert.DoesNotContain(answerer, line => forbidden.IsMatch(line));
        Assert.Contains(answerer, line => line.Contains("GuiaCatalogo", StringComparison.Ordinal));

        // Los demás documentos los lee otro, que tampoco conoce nada de eso: solo anota si no ha podido leerlos. Qué apartados salen lo vigila DocumentosUsuarioTests.
        var documents = SourceFiles.Value.Single(source => source.Relative == QuestionDocuments).Lines.Where(line => !IsComment(line)).ToList();
        Assert.DoesNotContain(documents, line => forbidden.IsMatch(line.Replace("ILogger<DocumentosUsuario>", "", StringComparison.Ordinal)));
    }

    [Fact]
    public void ElProyectoDeIaSoloDependeDeApplication()
    {
        // Sin Infrastructure ni Web, desde la IA no se llega a la base de datos ni a las pantallas.
        Assert.Equal(new[] { "ResidApp.Application.csproj" }, ProjectReferences(Path.Combine(Src(), "ResidApp.IA", "ResidApp.IA.csproj")));
    }

    [Fact]
    public void SoloLaWebYLaInfraestructuraUsanElProyectoDeIa()
    {
        var projects = Directory.EnumerateFiles(Src(), "*.csproj", SearchOption.AllDirectories)
            .Where(project => ProjectReferences(project).Contains("ResidApp.IA.csproj"))
            .Select(project => Path.GetFileName(project))
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(new[] { "ResidApp.Infrastructure.csproj", "ResidApp.Web.csproj" }, projects);

        var namespaceUsers = FilesMentioning(new Regex(@"\bResidApp\.IA\b")).Where(file => !file.StartsWith("ResidApp.IA/", StringComparison.Ordinal));
        Assert.Equal(AllowedNamespaceUsers.Order(StringComparer.Ordinal), namespaceUsers.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void LaFichaDeAlergiasEnfermedadesYMedicacion_NoLlegaALaIa()
    {
        var src = Src();
        // Los tipos de la ficha salen de sus propios ficheros: uno nuevo queda cubierto sin tocar esta prueba.
        var types = HealthBackgroundFiles
            .SelectMany(file => Declaration.Matches(File.ReadAllText(Path.Combine(src, file))).Select(match => match.Groups["name"].Value))
            .Distinct()
            .ToList();
        Assert.Contains("AllergyItem", types);
        Assert.Contains("ConditionItem", types);
        Assert.Contains("MedicationItem", types);
        Assert.Contains("IHealthBackgroundRepository", types);
        var healthBackgroundType = new Regex($@"\b(?:{string.Join('|', types)})\b");

        // Lo que puede llegar a Mistral: el proyecto de IA entero (código y prompts), lo que el dictado le manda (el caso de uso y su esquema) y quien monta las respuestas de
        // «Pregunta a ResidApp» con textos de la documentación de uso, que explica la pantalla de la ficha pero no lleva datos de nadie.
        var sentToMistral = Directory.EnumerateFiles(Path.Combine(src, "ResidApp.IA"), "*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".cs" or ".md")
            .Select(file => Relative(src, file))
            .Where(file => !IsBuildOutput(file))
            .Concat(new[] { Dictation, DictationSchema, QuestionAnswerer, QuestionDocuments });
        var problems = sentToMistral
            .Where(file => healthBackgroundType.IsMatch(File.ReadAllText(Path.Combine(src, file))))
            .Select(file => $"{file} nombra un tipo de la ficha.")
            .ToList();

        // Ni los prompts ni el esquema que el dictado manda a Mistral hablan de alergias, enfermedades ni medicación.
        problems.AddRange(Directory.EnumerateFiles(Path.Combine(src, "ResidApp.IA", "Prompts"), "*.md")
            .Where(prompt => HealthBackgroundWords.IsMatch(File.ReadAllText(prompt)))
            .Select(prompt => $"{Relative(src, prompt)} habla de alergias, enfermedades o medicación."));
        if (HealthBackgroundWords.IsMatch(DailyChangeDictationSchema.Build().ToJsonString()))
        {
            problems.Add("El esquema que el dictado manda a Mistral habla de alergias, enfermedades o medicación.");
        }

        Assert.True(problems.Count == 0,
            "La ficha de alergias, enfermedades y medicación no la lee ninguna función de IA (ADR 0011):" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    private static string Src() => Path.Combine(CenterTimeTests.Raiz(), "src");

    private static string Relative(string src, string file) => Path.GetRelativePath(src, file).Replace(Path.DirectorySeparatorChar, '/');

    private static bool IsBuildOutput(string relative) => relative.Split('/').Any(part => part is "obj" or "bin");

    /// <summary>Los ficheros de código y vistas de <c>src</c> que lo nombran en alguna línea que no es un comentario.</summary>
    private static List<string> FilesMentioning(Regex pattern) =>
        SourceFiles.Value
            .Where(file => file.Lines.Any(line => !IsComment(line) && pattern.IsMatch(line)))
            .Select(file => file.Relative)
            .Order(StringComparer.Ordinal)
            .ToList();

    private static bool IsComment(string line)
    {
        var trimmed = line.TrimStart();
        return trimmed.StartsWith("//", StringComparison.Ordinal) || trimmed.StartsWith('*') || trimmed.StartsWith("@*", StringComparison.Ordinal);
    }

    /// <summary>Los proyectos a los que apunta un .csproj, por el nombre del fichero (las rutas llevan «\», también en Linux).</summary>
    private static List<string> ProjectReferences(string project) =>
        XDocument.Load(project).Descendants("ProjectReference")
            .Select(reference => reference.Attribute("Include")!.Value.Replace('\\', '/').Split('/')[^1])
            .Order(StringComparer.Ordinal)
            .ToList();
}
