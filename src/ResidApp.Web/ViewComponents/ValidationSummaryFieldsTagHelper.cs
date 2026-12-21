using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace ResidApp.Web.ViewComponents;

/// <summary>Dice en el resumen de errores a qué campo corresponde cada aviso, para que site.js lo oculte al corregir ese campo. Los avisos sin campo (conflictos, permisos,
/// lecturas fallidas) no van en la lista: se quedan hasta el siguiente envío.</summary>
[HtmlTargetElement("div", Attributes = "asp-validation-summary")]
public sealed class ValidationSummaryFieldsTagHelper : TagHelper
{
    [HtmlAttributeNotBound]
    [ViewContext]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var fields = ViewContext.ViewData.ModelState
            .Where(entry => entry.Key.Length > 0)
            .SelectMany(entry => entry.Value!.Errors.Select(error => new { campo = entry.Key, aviso = error.ErrorMessage }))
            .ToList();
        if (fields.Count > 0)
        {
            output.Attributes.SetAttribute("data-campos-con-error", JsonSerializer.Serialize(fields));
        }
    }
}
