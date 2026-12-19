using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace ResidApp.Web.Models;

/// <summary>
/// Mensaje en español para las reglas de los formularios que no traen uno propio. Por defecto salen en inglés («The field … must be a string with a maximum
/// length of …»), en el servidor y en el navegador (data-val-*), y la interfaz va siempre en español (CLAUDE.md). Un mensaje propio (ErrorMessage) manda.
/// Si un formulario usa otra regla sin mensaje, SpanishValidationMessagesTests falla: añádela aquí.
/// </summary>
public sealed class SpanishValidationMessages : IValidationMetadataProvider
{
    public void CreateValidationMetadata(ValidationMetadataProviderContext context)
    {
        foreach (var attribute in context.ValidationMetadata.ValidatorMetadata.OfType<ValidationAttribute>())
        {
            if (attribute.ErrorMessage is null && attribute.ErrorMessageResourceType is null && attribute.ErrorMessageResourceName is null
                && DefaultMessage(attribute) is { } message)
            {
                attribute.ErrorMessage = message;
            }
        }
    }

    /// <summary>{0} es el nombre del campo; en la longitud, {1} es el máximo y {2} el mínimo; en el intervalo, {1} y {2} son los extremos.</summary>
    public static string? DefaultMessage(ValidationAttribute attribute) => attribute switch
    {
        StringLengthAttribute { MinimumLength: > 0 } => "«{0}» tiene que tener entre {2} y {1} caracteres.",
        StringLengthAttribute => "«{0}» puede tener como mucho {1} caracteres.",
        RequiredAttribute => "«{0}» es obligatorio.",
        RangeAttribute => "«{0}» tiene que estar entre {1} y {2}.",
        _ => null,
    };
}
