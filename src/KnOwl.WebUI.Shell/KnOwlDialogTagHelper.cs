using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Zoorce.Web.UI.Foundation.Components;

namespace KnOwl.WebUI.Shell;

/// <summary>Composes native Razor forms and workflow content inside an accessible shared dialog.</summary>
[HtmlTargetElement("knowl-dialog", Attributes = "id,title")]
public sealed class KnOwlDialogTagHelper(IViewComponentHelper components) : TagHelper
{
    /// <summary>Gets or sets the dialog identifier used by existing workflow scripts.</summary>
    public string Id { get; set; } = string.Empty;
    /// <summary>Gets or sets the accessible dialog name.</summary>
    public string Title { get; set; } = string.Empty;
    /// <summary>Gets or sets the shared width token.</summary>
    public string Size { get; set; } = "default";
    /// <summary>Gets or sets a fixed dialog height for an embedded workspace.</summary>
    public string? FixedHeight { get; set; }
    /// <summary>Gets or sets the generated header treatment.</summary>
    public ZoorceDialogHeaderMode HeaderMode { get; set; } = ZoorceDialogHeaderMode.None;
    /// <summary>Gets or sets whether the generated header includes a close control.</summary>
    public bool ShowCloseButton { get; set; }
    /// <summary>Gets or sets the spacing around the supplied workflow content.</summary>
    public ZoorceDialogBodyPadding BodyPadding { get; set; } = ZoorceDialogBodyPadding.None;
    /// <summary>Gets or sets the current Razor view context.</summary>
    [ViewContext, HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    /// <summary>Renders child content once while preserving native binding and antiforgery fields.</summary>
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var body = await output.GetChildContentAsync();
        if (components is IViewContextAware contextual) contextual.Contextualize(ViewContext);
        var dialog = await components.InvokeAsync("ZoorceDialog", new
        {
            options = new ZoorceDialogOptions
            {
                Id = Id, Title = Title, Size = Size, FixedHeight = FixedHeight, Body = body,
                HeaderMode = HeaderMode, ShowCloseButton = ShowCloseButton, BodyPadding = BodyPadding
            }
        });
        output.TagName = null;
        output.Attributes.Clear();
        output.Content.SetHtmlContent(dialog);
    }
}
