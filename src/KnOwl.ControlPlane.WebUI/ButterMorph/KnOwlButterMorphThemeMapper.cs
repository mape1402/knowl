using ButterMorph.Web.Razor;
using KnOwl.WebUI.Shell;
using Microsoft.Extensions.Options;
using Zoorce.Web.UI.Layout;
using Zoorce.Web.UI.Theming;

namespace KnOwl.ControlPlane.WebUI.ButterMorph;

/// <summary>Maps the resolved shared shell palette into the existing ButterMorph theme API.</summary>
public sealed class KnOwlButterMorphThemeMapper(
    IOptions<KnOwlControlPlaneThemeOptions> hostTheme,
    KnOwlThemeColorResolver colors)
{
    /// <summary>Applies shared semantic colors without changing designer sessions or host callbacks.</summary>
    public void Apply(ZoorceShellOptions source, ButterMorphDesignerThemeOptions target)
    {
        target.DefaultMode = source.DefaultTheme == ZoorceThemeMode.Dark
            ? ButterMorphDesignerThemeMode.Dark : ButterMorphDesignerThemeMode.Light;
        target.Mode = target.DefaultMode;
        ApplyPalette(source.Light, hostTheme.Value.Light, target.Light);
        ApplyPalette(source.Dark, hostTheme.Value.Dark, target.Dark);
    }

    private void ApplyPalette(ZoorceThemePalette source, KnOwlControlPlaneThemePaletteOptions branding, ButterMorphDesignerThemePaletteOptions target)
    {
        target.PrimaryColor = source.Primary;
        target.PrimaryHoverColor = source.PrimaryHover;
        target.PrimaryDarkColor = source.PrimaryHover;
        target.BackgroundColor = source.Canvas;
        target.SurfaceColor = source.Surface;
        target.SurfaceSoftColor = source.Subtle;
        target.TextColor = source.Text;
        target.MutedTextColor = source.Muted;
        target.BorderColor = source.Border;
        target.StrongBorderColor = $"color-mix(in srgb, {source.Primary} 35%, {source.Border})";
        target.DangerColor = source.Danger;
        target.SidebarBackgroundColor = source.Sidebar;
        // Legacy default branding must follow the resolved shell preset, just like its primary color.
        var legacy = new KnOwlControlPlaneThemeOptions();
        var original = ReferenceEquals(branding, hostTheme.Value.Dark) ? legacy.Dark : legacy.Light;
        target.SidebarBrandBackgroundColor = string.Equals(branding.SidebarBrandBackgroundColor, original.SidebarBrandBackgroundColor, StringComparison.OrdinalIgnoreCase)
            ? source.Primary
            : colors.Resolve(branding.SidebarBrandBackgroundColor, source.Primary);
        target.SidebarBorderColor = source.Border;
        target.SidebarTextColor = source.SidebarText;
        target.SidebarMutedTextColor = source.SidebarMuted;
        target.SidebarActiveTextColor = source.SidebarText;
    }
}
