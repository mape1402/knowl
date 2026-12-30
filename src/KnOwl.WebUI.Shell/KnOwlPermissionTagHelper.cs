using Microsoft.AspNetCore.Razor.TagHelpers;

namespace KnOwl.WebUI.Shell;

/// <summary>Hides an action when its canonical permission is unavailable without replacing server authorization.</summary>
[HtmlTargetElement(Attributes = "knowl-permission")]
public sealed class KnOwlPermissionTagHelper(KnOwlActionVisibility visibility) : TagHelper
{
    /// <inheritdoc />
    public override int Order => int.MaxValue;

    /// <summary>Gets or sets the server-defined canonical action permission.</summary>
    [HtmlAttributeName("knowl-permission")]
    public string PermissionKey { get; set; } = string.Empty;

    /// <summary>Gets or sets whether a denied button retains its readable label in a disabled state.</summary>
    [HtmlAttributeName("knowl-disable-when-denied")]
    public bool DisableWhenDenied { get; set; }

    /// <inheritdoc />
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        output.Attributes.RemoveAll("knowl-permission");
        output.Attributes.RemoveAll("knowl-disable-when-denied");
        if (await visibility.CanAsync(PermissionKey)) return;
        if (DisableWhenDenied && string.Equals(output.TagName, "button", StringComparison.OrdinalIgnoreCase))
        {
            output.Attributes.SetAttribute("disabled", "disabled");
            output.Attributes.SetAttribute("aria-disabled", "true");
        }
        else output.SuppressOutput();
    }
}
