using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Zoorce.Web.UI.Foundation.Components;

namespace KnOwl.WebUI.Shell;

/// <summary>Composes existing native action markup inside the accessible shared dropdown lifecycle.</summary>
[HtmlTargetElement("knowl-menu", Attributes = "text")]
public sealed class KnOwlMenuTagHelper(IViewComponentHelper components) : TagHelper
{
    /// <summary>Gets or sets the optional menu identifier.</summary>
    public string? Id { get; set; }
    /// <summary>Gets or sets the accessible trigger label.</summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>Gets or sets the current view context.</summary>
    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    /// <summary>Renders native links and POST forms through the shared menu content slot.</summary>
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var content = await output.GetChildContentAsync();
        if (components is IViewContextAware contextual) contextual.Contextualize(ViewContext);
        var menu = await components.InvokeAsync("ZoorceDropdownMenu", new
        {
            options = new ZoorceDropdownMenuOptions
            {
                Id = Id ?? $"knowl-menu-{Guid.NewGuid():N}", Text = Text, AlignEnd = true, Content = content
            }
        });
        output.TagName = null;
        output.Attributes.Clear();
        output.Content.SetHtmlContent(menu);
    }
}
