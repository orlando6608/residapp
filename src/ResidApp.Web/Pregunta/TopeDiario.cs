using ResidApp.Shared;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// Un tope diario para todo el servicio, con su ajuste y su cifra por defecto (si falta o no es un número). Cuenta <b>antes</b> de enviar nada a Mistral y no devuelve la cuenta
/// si el envío falla. El día es el de Madrid. Es un freno de gasto, no una garantía: vive en memoria, se pierde al reiniciar la Web App y cada instancia cuenta lo suyo. Lo firme
/// es el tope de gasto del espacio de trabajo de Mistral, que corta con un 402. No guarda nada de quien pregunta: solo el día y cuántas van.
/// </summary>
public class TopeDiario(TimeProvider clock, IConfiguration configuration, string clave, int porDefecto)
{
    private readonly Lock _cerrojo = new();
    private DateOnly _dia;
    private int _usadas;

    /// <summary>Cuenta una pregunta si queda alguna hoy. Falso si ya se ha llegado al tope.</summary>
    public bool Reservar()
    {
        var tope = int.TryParse(configuration[clave], out var valor) ? valor : porDefecto;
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
