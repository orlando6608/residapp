using System.Text.RegularExpressions;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// La comprobación de «Pregunta a ResidApp» antes de buscar y antes de guardar (ADR 0022, apartado 5; lectura de privacidad, O7): un correo, un DNI escrito con puntos,
/// espacios o guiones, seis o más cifras seguidas (DNI, NIE, historia clínica…) o nueve o más con espacios (también el duro, que llega al pegar desde un móvil), puntos,
/// barras o guiones (también los largos) entre ellas (teléfonos, Seguridad Social). Mira formatos, no el sentido: no ve una edad, una fecha o un caso real contado sin
/// números, ni cifras de otros alfabetos, y no se presenta como una garantía. La página repite el mismo <see cref="Patron"/> antes de enviar nada (una prueba comprueba
/// que es el mismo texto).
/// </summary>
public static partial class DatosQueIdentifican
{
    public const string Patron = @"[^\s@]+@[^\s@]+\.[^\s@]+|[0-9]{6,}|[0-9](?:[\s./\-–—]?[0-9]){8,}|[0-9]{1,2}[\s.\-–—][0-9]{3}[\s.\-–—][0-9]{3}";

    /// <summary>Lo más que se admite en una pregunta o en un comentario: un caso inventado cabe; un historial, no.</summary>
    public const int Maximo = 600;

    [GeneratedRegex(Patron)]
    private static partial Regex Datos();

    public static bool Contiene(string? texto) => texto is not null && Datos().IsMatch(texto);
}
