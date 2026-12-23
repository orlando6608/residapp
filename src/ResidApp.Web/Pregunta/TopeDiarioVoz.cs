using ResidApp.Shared;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// El tope diario de preguntas habladas de «Pregunta a ResidApp» para todo el servicio (ADR 0022, paso 3; lectura del DPO, 15.5): <see cref="Clave"/> (30 si no es un
/// número). Cuenta <b>antes</b> de mandar el audio a Mistral y no devuelve la cuenta si la transcripción falla. El día es el de Madrid. Es un freno de gasto, no una garantía:
/// vive en memoria, se pierde al reiniciar la Web App y cada instancia cuenta lo suyo. Lo firme es el tope de gasto del espacio de trabajo de Mistral, que corta con un 402.
/// No guarda nada de quien pregunta: solo el día y cuántas van.
/// </summary>
public sealed class TopeDiarioVoz(TimeProvider clock, IConfiguration configuration)
{
    public const string Clave = "PendientesCj:Pregunta:VozAlDia";
    public const int PorDefecto = 30;

    private readonly Lock _cerrojo = new();
    private DateOnly _dia;
    private int _usadas;

    /// <summary>Cuenta una pregunta hablada si queda alguna hoy. Falso si ya se ha llegado al tope.</summary>
    public bool Reservar()
    {
        var tope = int.TryParse(configuration[Clave], out var valor) ? valor : PorDefecto;
        var hoy = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), CenterTime.Madrid).DateTime);
        lock (_cerrojo)
        {
            if (hoy != _dia)
            {
                _dia = hoy;
                _usadas = 0;
            }

            if (_usadas >= tope)
            {
                return false;
            }

            _usadas++;
            return true;
        }
    }
}
