using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Zoorce.Web.UI.Forms;

namespace KnOwl.WebUI.Shell.Forms;

/// <summary>Renders a typed shared field for an unchanged Razor Page binding expression.</summary>
[HtmlTargetElement("knowl-field", Attributes = "asp-for")]
public sealed class KnOwlFieldTagHelper(IViewComponentHelper components, KnOwlFormFieldFactory fields) : TagHelper
{
    /// <summary>Gets or sets the original model expression.</summary>
    [HtmlAttributeName("asp-for")]
    public ModelExpression For { get; set; } = default!;
    /// <summary>Gets or sets the current MVC view context.</summary>
    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;
    /// <summary>Gets or sets the field kind, inferred for booleans when omitted.</summary>
    public KnOwlFormFieldKind Kind { get; set; } = KnOwlFormFieldKind.Auto;
    /// <summary>Gets or sets an existing script's DOM identifier.</summary>
    public string? Id { get; set; }
    /// <summary>Gets or sets the optional visible label.</summary>
    public string? Label { get; set; }
    /// <summary>Gets or sets supporting copy.</summary>
    public string? Description { get; set; }
    /// <summary>Gets or sets an entry placeholder.</summary>
    public string? Placeholder { get; set; }
    /// <summary>Gets or sets whether the field is immutable.</summary>
    [HtmlAttributeName("readonly")]
    public bool ReadOnly { get; set; }
    /// <summary>Gets or sets whether the field is excluded from submission.</summary>
    public bool Disabled { get; set; }
    /// <summary>Gets or sets the maximum accepted text length.</summary>
    [HtmlAttributeName("maxlength")]
    public int? MaximumLength { get; set; }
    /// <summary>Gets or sets the multiline row count.</summary>
    public int Rows { get; set; } = 4;
    /// <summary>Gets or sets an existing numeric lower bound.</summary>
    [HtmlAttributeName("min")]
    public decimal? Minimum { get; set; }
    /// <summary>Gets or sets an existing numeric upper bound.</summary>
    [HtmlAttributeName("max")]
    public decimal? Maximum { get; set; }
    /// <summary>Gets or sets an existing numeric increment.</summary>
    public decimal? Step { get; set; }
    /// <summary>Gets or sets existing server-provided choices.</summary>
    public IEnumerable<SelectListItem> Choices { get; set; } = [];

    /// <summary>Renders the shared field and preserves MVC's unchecked boolean submission behavior.</summary>
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var field = fields.Create(For, ViewContext.ViewData, new KnOwlFormFieldSettings
        {
            Kind = Kind, Id = Id, Label = Label, Description = Description, Placeholder = Placeholder,
            ReadOnly = ReadOnly, Disabled = Disabled, MaximumLength = MaximumLength, Rows = Rows, Choices = Choices,
            Minimum = Minimum, Maximum = Maximum, Step = Step
        });
        if (components is IViewContextAware contextual) contextual.Contextualize(ViewContext);
        var componentName = field switch
        {
            ZoorceHiddenInputOptions => "ZoorceHiddenInput", ZoorceCheckboxOptions => "ZoorceCheckbox",
            ZoorceTextAreaOptions => "ZoorceTextArea", ZoorceSelectOptions => "ZoorceSelect",
            ZoorceNumericInputOptions => "ZoorceNumericInput", _ => "ZoorceTextInput"
        };
        var content = new HtmlContentBuilder().AppendHtml(await components.InvokeAsync(componentName, new { options = field }));
        if (field is ZoorceCheckboxOptions && !field.Disabled)
        {
            var uncheckedValue = new TagBuilder("input") { TagRenderMode = TagRenderMode.SelfClosing };
            uncheckedValue.Attributes["type"] = "hidden";
            uncheckedValue.Attributes["name"] = field.Name;
            uncheckedValue.Attributes["value"] = "false";
            content.AppendHtml(uncheckedValue);
        }
        output.TagName = null;
        output.Attributes.Clear();
        output.Content.SetHtmlContent(content);
    }
}
