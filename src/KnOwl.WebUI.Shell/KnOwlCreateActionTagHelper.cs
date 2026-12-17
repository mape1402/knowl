using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Zoorce.Web.UI.Foundation.Components;

namespace KnOwl.WebUI.Shell;

/// <summary>Hosts the same floating create component used by Krackend while retaining native action attributes.</summary>
[HtmlTargetElement("knowl-create-action", Attributes = "id,label")]
public sealed class KnOwlCreateActionTagHelper(IViewComponentHelper components) : TagHelper
{
    /// <summary>Gets or sets the original action button identifier.</summary>
    public string Id { get; set; } = string.Empty;
    /// <summary>Gets or sets the accessible create action name.</summary>
    public string Label { get; set; } = string.Empty;
    /// <summary>Gets or sets an optional local create page destination.</summary>
    public string? Url { get; set; }
    /// <summary>Gets or sets whether creation is currently disabled.</summary>
    public bool Disabled { get; set; }
    /// <summary>Gets or sets the current Razor view context.</summary>
    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;
    /// <summary>Renders a single Zoorce floating button inside the native workflow action host.</summary>
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        if (components is IViewContextAware contextual) contextual.Contextualize(ViewContext);
        output.TagName = "div"; output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.RemoveAll("id"); output.Attributes.RemoveAll("label"); output.Attributes.RemoveAll("url"); output.Attributes.RemoveAll("disabled");
        output.Attributes.SetAttribute("class", "knowl-create-floating");
        output.Attributes.SetAttribute("data-knowl-create-host", "");
        if (!string.IsNullOrEmpty(Url)) output.Attributes.SetAttribute("data-knowl-create-url", Url);
        output.Content.SetHtmlContent(await components.InvokeAsync("ZoorceFloatingActionButton", new { options = new ZoorceFloatingActionButtonOptions { Id = Id, Label = Label, Icon = "+", Disabled = Disabled } }));
    }
}
