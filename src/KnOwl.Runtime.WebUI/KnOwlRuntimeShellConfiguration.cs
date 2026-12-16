using Microsoft.Extensions.Options;
using Zoorce.Web.UI.Layout;
using Zoorce.Web.UI.Theming;

namespace KnOwl.Runtime.WebUI;

/// <summary>Applies Runtime host identity and home configuration to the shared shell.</summary>
public sealed class KnOwlRuntimeShellConfiguration : IConfigureOptions<ZoorceShellOptions>
{
    private readonly IOptions<KnOwlRuntimeThemeOptions> _theme;
    private readonly IOptions<KnOwlRuntimeHomeOptions> _home;

    /// <summary>Initializes the adapter with the Runtime's existing host options.</summary>
    public KnOwlRuntimeShellConfiguration(IOptions<KnOwlRuntimeThemeOptions> theme, IOptions<KnOwlRuntimeHomeOptions> home)
    {
        _theme = theme;
        _home = home;
    }

    /// <summary>Configures shared shell presentation without changing Runtime behavior.</summary>
    public void Configure(ZoorceShellOptions options)
    {
        var theme = _theme.Value;
        var home = _home.Value.Path;
        options.ApplicationName = string.IsNullOrWhiteSpace(theme.Title) ? "KnOwl Runtime" : theme.Title;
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
