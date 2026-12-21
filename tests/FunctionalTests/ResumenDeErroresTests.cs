using System.Text.Json;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using ResidApp.Web.ViewComponents;

namespace ResidApp.FunctionalTests;

/// <summary>site.js oculta un aviso del resumen de errores al corregir su campo. Los avisos sin campo (conflictos, permisos, lecturas fallidas) no pueden ir en la lista: se
/// quitarían de la vista sin haberse resuelto.</summary>
public sealed class ResumenDeErroresTests
{
    [Fact]
    public void ElResumen_DiceElCampoDeCadaAviso_YDejaFueraLosQueNoTienenCampo()
    {
        var modelState = new ModelStateDictionary();
        modelState.AddModelError(string.Empty, "Los datos han cambiado.");
        modelState.AddModelError("Form.Unidades", "Elige al menos una unidad.");

        var listed = JsonSerializer.Deserialize<JsonElement[]>(Render(modelState)!)!;

        var only = Assert.Single(listed);
        Assert.Equal("Form.Unidades", only.GetProperty("campo").GetString());
        Assert.Equal("Elige al menos una unidad.", only.GetProperty("aviso").GetString());
    }

    [Fact]
    public void SiNingunAvisoTieneCampo_ElResumenNoLlevaLaLista()
    {
        var modelState = new ModelStateDictionary();
        modelState.AddModelError(string.Empty, "Los datos han cambiado.");

        Assert.Null(Render(modelState));
    }

    private static string? Render(ModelStateDictionary modelState)
    {
        var helper = new ValidationSummaryFieldsTagHelper
        {
            ViewContext = new ViewContext { ViewData = new ViewDataDictionary(new EmptyModelMetadataProvider(), modelState) },
        };
        var output = new TagHelperOutput("div", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        helper.Process(new TagHelperContext([], new Dictionary<object, object>(), "prueba"), output);
        return output.Attributes["data-campos-con-error"]?.Value as string;
    }
}
