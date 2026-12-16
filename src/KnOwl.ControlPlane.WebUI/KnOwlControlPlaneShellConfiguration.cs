using Microsoft.Extensions.Options;
using Zoorce.Web.UI.Layout;
using Zoorce.Web.UI.Theming;

namespace KnOwl.ControlPlane.WebUI;

/// <summary>Applies KnOwl Control Plane identity and home configuration to the shared shell.</summary>
public sealed class KnOwlControlPlaneShellConfiguration : IConfigureOptions<ZoorceShellOptions>
{
    private readonly IOptions<KnOwlControlPlaneThemeOptions> _theme;
    private readonly IOptions<KnOwlControlPlaneHomeOptions> _home;

    /// <summary>Initializes the adapter with existing host options.</summary>
    public KnOwlControlPlaneShellConfiguration(IOptions<KnOwlControlPlaneThemeOptions> theme, IOptions<KnOwlControlPlaneHomeOptions> home)
    {
        _theme = theme;
        _home = home;
    }

    /// <summary>Configures the reusable shell while retaining the host's identity and route.</summary>
    public void Configure(ZoorceShellOptions options)
    {
        var theme = _theme.Value;
        var home = _home.Value.Path;
        options.ApplicationName = string.IsNullOrWhiteSpace(theme.Title) ? "KnOwl" : theme.Title;
        options.HomeUrl = "~" + (string.IsNullOrWhiteSpace(home) || !home.StartsWith('/') ? "/" : home);
        options.BrandMark = "K";
        options.BrandImageUrl = theme.IconImageUrl;
        options.BrandIconCssClass = theme.IconCssClass;
        options.BrandSubtitle = null;
        options.ShowSidebarStatus = false;
        options.DefaultTheme = theme.Mode == KnOwlThemeMode.Dark ? ZoorceThemeMode.Dark : ZoorceThemeMode.Light;
        options.UseThemePreset(ZoorceThemePreset.Verdant);
    }
}
