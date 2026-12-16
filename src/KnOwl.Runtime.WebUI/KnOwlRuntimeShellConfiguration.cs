using Microsoft.Extensions.Options;
using KnOwl.WebUI.Shell;
using Zoorce.Web.UI.Layout;
using Zoorce.Web.UI.Theming;

namespace KnOwl.Runtime.WebUI;

/// <summary>Applies Runtime host identity and home configuration to the shared shell.</summary>
public sealed class KnOwlRuntimeShellConfiguration : IConfigureOptions<ZoorceShellOptions>
{
    private readonly KnOwlThemeColorResolver _colors;
    private readonly IOptions<KnOwlRuntimeThemeOptions> _theme;
    private readonly IOptions<KnOwlRuntimeHomeOptions> _home;

    /// <summary>Initializes the adapter with the Runtime's existing host options.</summary>
    public KnOwlRuntimeShellConfiguration(IOptions<KnOwlRuntimeThemeOptions> theme, IOptions<KnOwlRuntimeHomeOptions> home, KnOwlThemeColorResolver colors)
    {
        _colors = colors;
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
        var defaults = new KnOwlRuntimeThemeOptions();
        ApplyPalette(theme.Light, defaults.Light, options.Light);
        ApplyPalette(theme.Dark, defaults.Dark, options.Dark);
    }

    private void ApplyPalette(KnOwlRuntimeThemePaletteOptions source, KnOwlRuntimeThemePaletteOptions defaults, ZoorceThemePalette target)
    {
        target.Primary = _colors.Resolve(source.PrimaryColor, defaults.PrimaryColor);
        target.PrimaryHover = _colors.Resolve(source.PrimaryHoverColor, defaults.PrimaryHoverColor);
        target.Sidebar = _colors.Resolve(source.SidebarBackgroundColor, defaults.SidebarBackgroundColor);
        target.SidebarText = _colors.Resolve(source.SidebarTextColor, defaults.SidebarTextColor);
        target.SidebarMuted = _colors.Resolve(source.SidebarMutedTextColor, defaults.SidebarMutedTextColor);
        target.Canvas = _colors.Resolve(source.ContentBackgroundColor, defaults.ContentBackgroundColor);
        target.Surface = _colors.Resolve(source.SurfaceColor, defaults.SurfaceColor);
        target.Text = _colors.Resolve(source.TextColor, defaults.TextColor);
        target.Muted = _colors.Resolve(source.MutedTextColor, defaults.MutedTextColor);
        target.Border = _colors.Resolve(source.BorderColor, defaults.BorderColor);
        target.Subtle = _colors.Resolve(source.SubtleBackgroundColor, defaults.SubtleBackgroundColor);
        target.CodeCanvas = _colors.Resolve(source.CodeBackgroundColor, defaults.CodeBackgroundColor);
        target.CodeText = _colors.Resolve(source.CodeTextColor, defaults.CodeTextColor);
        target.Shadow = _colors.ResolveRaw(source.ShadowColor, defaults.ShadowColor);
        target.PrimaryForeground = _colors.Foreground(target.Primary);
        if (!string.Equals(target.Primary, defaults.PrimaryColor, StringComparison.OrdinalIgnoreCase))
        {
            target.PrimarySoft = $"color-mix(in srgb, {target.Primary} 12%, {target.Surface})";
            target.Glow = $"color-mix(in srgb, {target.Primary} 18%, transparent)";
        }
        if (!string.Equals(target.Surface, defaults.SurfaceColor, StringComparison.OrdinalIgnoreCase))
            target.Elevated = $"color-mix(in srgb, {target.Surface} 94%, {target.Primary})";
        if (!string.Equals(target.CodeCanvas, defaults.CodeBackgroundColor, StringComparison.OrdinalIgnoreCase))
            target.CodeControlSurface = target.CodeCanvas;
        if (!string.Equals(target.CodeText, defaults.CodeTextColor, StringComparison.OrdinalIgnoreCase))
            target.CodeControlText = target.CodeText;
        if (!string.Equals(target.Border, defaults.BorderColor, StringComparison.OrdinalIgnoreCase))
            target.CodeBorder = target.Border;
    }
}
