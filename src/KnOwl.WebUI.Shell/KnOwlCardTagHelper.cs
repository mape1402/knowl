using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Zoorce.Web.UI.Foundation.Components;

namespace KnOwl.WebUI.Shell;

/// <summary>Composes existing Razor content inside a shared card while preserving its native child forms.</summary>
[HtmlTargetElement("knowl-card")]
public sealed class KnOwlCardTagHelper(IViewComponentHelper components) : TagHelper
{
    /// <summary>Gets or sets the optional card identifier.</summary>
    public string? Id { get; set; }
    /// <summary>Gets or sets whether the shared surface exposes keyboard activation for a host action.</summary>
    public bool Interactive { get; set; }
    /// <summary>Gets or sets the current view context.</summary>
    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    /// <summary>Renders child Razor content exactly once inside the shared card surface.</summary>
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var body = await output.GetChildContentAsync();
        if (components is IViewContextAware contextual) contextual.Contextualize(ViewContext);
        var card = await components.InvokeAsync("ZoorceCard", new
        {
            options = new ZoorceCardOptions { Id = Id ?? $"knowl-card-{Guid.NewGuid():N}", Body = body, Interactive = Interactive }
        });
        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.RemoveAll("id");
        var existingClass = output.Attributes["class"]?.Value?.ToString();
        output.Attributes.SetAttribute("class", $"knowl-shared-surface {existingClass}".TrimEnd());
        output.Content.SetHtmlContent(card);
    }
}
