namespace ResidApp.Web.Pregunta;

/// <summary>El tope diario de preguntas habladas de «Pregunta a ResidApp» (ADR 0022, paso 3; lectura del DPO, 15.5): <see cref="Clave"/>, 30 por defecto.</summary>
public sealed class TopeDiarioVoz(TimeProvider clock, IConfiguration configuration) : TopeDiario(clock, configuration, Clave, PorDefecto)
{
    public const string Clave = "PendientesCj:Pregunta:VozAlDia";
    public const int PorDefecto = 30;
}
