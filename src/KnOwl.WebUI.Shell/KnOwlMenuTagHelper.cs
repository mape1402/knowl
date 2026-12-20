using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace KnOwl.WebUI.Shell;

/// <summary>Renders compact icon actions while preserving native links, POST forms and accessible menu semantics.</summary>
[HtmlTargetElement("knowl-menu", Attributes = "text")]
public sealed class KnOwlMenuTagHelper : TagHelper
{
    /// <summary>Gets or sets the optional stable menu identifier.</summary>
    public string? Id { get; set; }
    /// <summary>Gets or sets the accessible trigger label.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>Renders an icon trigger and native action content using shared Zoorce menu primitives.</summary>
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var content = await output.GetChildContentAsync();
        var id = Id ?? $"knowl-menu-{Guid.NewGuid():N}";
        output.TagName = "div";
        output.TagMode = TagMode.StartTagAndEndTag;
        output.Attributes.SetAttribute("class", "z-dropdown-menu knowl-action-menu");
        output.Attributes.SetAttribute("data-knowl-menu", "");
        var trigger = new TagBuilder("button");
        trigger.AddCssClass("z-button z-button-ghost knowl-icon-action");
        trigger.Attributes["id"] = id + "-trigger";
        trigger.Attributes["type"] = "button";
        trigger.Attributes["aria-label"] = Text;
        trigger.Attributes["title"] = Text;
        trigger.Attributes["aria-haspopup"] = "menu";
        trigger.Attributes["aria-expanded"] = "false";
        trigger.Attributes["aria-controls"] = id + "-menu";
        trigger.Attributes["data-knowl-menu-trigger"] = "";
        trigger.InnerHtml.AppendHtml("<i class=\"bi bi-three-dots-vertical\" aria-hidden=\"true\"></i>");
        var menu = new TagBuilder("div");
        menu.AddCssClass("z-menu-popover knowl-action-popover");
        menu.Attributes["id"] = id + "-menu";
        menu.Attributes["role"] = "menu";
        menu.Attributes["aria-labelledby"] = id + "-trigger";
        menu.Attributes["hidden"] = "";
        menu.Attributes["data-knowl-menu-popover"] = "";
        menu.InnerHtml.AppendHtml(content);
        output.Content.AppendHtml(trigger).AppendHtml(menu);
    }
}
