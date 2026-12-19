using System.ComponentModel.DataAnnotations;
using System.Reflection;
using ResidApp.Web.Models;

namespace ResidApp.FunctionalTests;

/// <summary>Toda regla de un formulario de la web sin mensaje propio tiene uno en español en SpanishValidationMessages: si no, saldría en inglés
/// («The field … must be …»), en la pantalla y en el navegador.</summary>
public class SpanishValidationMessagesTests
{
    [Fact]
    public void Toda_regla_sin_mensaje_propio_de_un_formulario_tiene_uno_en_espanol()
    {
        var withoutMessage = typeof(SpanishValidationMessages).Assembly.GetTypes()
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .SelectMany(property => property.GetCustomAttributes<ValidationAttribute>()
                    // DataType solo dice cómo pintar el campo (fecha, correo…): nunca da un error.
                    .Where(attribute => attribute is not DataTypeAttribute && attribute.ErrorMessage is null && attribute.ErrorMessageResourceName is null)
                    .Select(attribute => (Where: $"{type.Name}.{property.Name}", Attribute: attribute))))
            .ToList();

        Assert.NotEmpty(withoutMessage);
        Assert.Empty(withoutMessage.Where(rule => SpanishValidationMessages.DefaultMessage(rule.Attribute) is null)
            .Select(rule => $"{rule.Where}: {rule.Attribute.GetType().Name}"));
    }

    [Fact]
    public void Los_mensajes_dicen_el_campo_y_el_limite()
    {
        static string Format(ValidationAttribute attribute)
        {
            attribute.ErrorMessage = SpanishValidationMessages.DefaultMessage(attribute);
            return attribute.FormatErrorMessage("Motivo");
        }

        Assert.Equal("«Motivo» puede tener como mucho 500 caracteres.", Format(new StringLengthAttribute(500)));
        Assert.Equal("«Motivo» tiene que tener entre 2 y 500 caracteres.", Format(new StringLengthAttribute(500) { MinimumLength = 2 }));
        Assert.Equal("«Motivo» es obligatorio.", Format(new RequiredAttribute()));
        Assert.Equal("«Motivo» tiene que estar entre 1 y 10.", Format(new RangeAttribute(1, 10)));
    }
}
