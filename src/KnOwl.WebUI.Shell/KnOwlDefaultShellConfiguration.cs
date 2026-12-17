using Microsoft.Extensions.Options;
using Zoorce.Web.UI.Layout;
using Zoorce.Web.UI.Theming;

namespace KnOwl.WebUI.Shell;

/// <summary>Provides Athena's shared palette before any module or explicit host configuration is applied.</summary>
public sealed class KnOwlDefaultShellConfiguration : IConfigureOptions<ZoorceShellOptions>
{
    /// <summary>Applies the standard Azure preset to standalone and composed KnOwl UI hosts.</summary>
    public void Configure(ZoorceShellOptions options) => options.UseThemePreset(ZoorceThemePreset.Azure);
}
