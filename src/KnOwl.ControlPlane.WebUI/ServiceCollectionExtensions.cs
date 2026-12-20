using KnOwl.ControlPlane.WebUI.ButterMorph;
using KnOwl.ControlPlane.WebUI.Navigation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using KnOwl.WebUI.Shell;
using Zoorce.Web.UI.Abstractions.Navigation;
using Zoorce.Web.UI.Layout;
using ButterMorph.Web.Razor;

namespace KnOwl.ControlPlane.WebUI;

/// <summary>
/// Registers KnOwl Control Plane Web UI services.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds the Control Plane Web UI module and its ButterMorph designer adapters.
    /// </summary>
    public static IServiceCollection AddKnOwlControlPlaneWebUI(
        this IServiceCollection services,
        Action<KnOwlControlPlaneThemeOptions>? configure = null,
        Action<KnOwlControlPlaneHomeOptions>? configureHome = null)
    {
        var themeOptions = new KnOwlControlPlaneThemeOptions();
        configure?.Invoke(themeOptions);
        var homeOptions = new KnOwlControlPlaneHomeOptions();
        configureHome?.Invoke(homeOptions);

        services.AddOptions<KnOwlControlPlaneThemeOptions>()
            .Configure(options => CopyThemeOptions(themeOptions, options));
        services.AddOptions<KnOwlControlPlaneHomeOptions>()
            .Configure(options => CopyHomeOptions(homeOptions, options));

        services.AddScoped<IMenuService, MenuService>();
        services.TryAddScoped<INavigationProvider, KnOwlControlPlaneNavigationProvider>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IConfigureOptions<ZoorceShellOptions>, KnOwlControlPlaneShellConfiguration>());
        services.AddKnOwlWebUIShell();
        services.AddKnOwlButterMorphDesigner(themeOptions);
        services.TryAddSingleton<KnOwlButterMorphThemeMapper>();
        services.AddOptions<ButterMorphRazorDesignerOptions>()
            .Configure<IOptions<ZoorceShellOptions>, KnOwlButterMorphThemeMapper>(
                (options, shell, mapper) => mapper.Apply(shell.Value, options.Theme));
        return services;
    }

    private static void CopyThemeOptions(KnOwlControlPlaneThemeOptions source, KnOwlControlPlaneThemeOptions target)
    {
        target.Title = source.Title;
        target.Mode = source.Mode;
        target.IconCssClass = source.IconCssClass;
        target.IconImageUrl = source.IconImageUrl;
        CopyPalette(source.Light, target.Light);
        CopyPalette(source.Dark, target.Dark);
    }

    private static void CopyPalette(KnOwlControlPlaneThemePaletteOptions source, KnOwlControlPlaneThemePaletteOptions target)
    {
        target.PrimaryColor = source.PrimaryColor;
        target.PrimaryHoverColor = source.PrimaryHoverColor;
        target.SidebarBackgroundColor = source.SidebarBackgroundColor;
        target.SidebarBrandBackgroundColor = source.SidebarBrandBackgroundColor;
        target.SidebarTextColor = source.SidebarTextColor;
        target.SidebarMutedTextColor = source.SidebarMutedTextColor;
        target.ContentBackgroundColor = source.ContentBackgroundColor;
        target.SurfaceColor = source.SurfaceColor;
        target.TextColor = source.TextColor;
        target.MutedTextColor = source.MutedTextColor;
        target.BorderColor = source.BorderColor;
        target.SubtleBackgroundColor = source.SubtleBackgroundColor;
        target.CodeBackgroundColor = source.CodeBackgroundColor;
        target.CodeTextColor = source.CodeTextColor;
        target.ShadowColor = source.ShadowColor;
    }

    private static void CopyHomeOptions(KnOwlControlPlaneHomeOptions source, KnOwlControlPlaneHomeOptions target)
    {
        target.Path = source.Path;
        target.RedirectRootToPath = source.RedirectRootToPath;
        target.Title = source.Title;
        target.Subtitle = source.Subtitle;
        target.ShowQuickAccess = source.ShowQuickAccess;
        target.ShowOverview = source.ShowOverview;
        target.ShowGettingStarted = source.ShowGettingStarted;

        target.QuickAccessCards.Clear();
        foreach (var card in source.QuickAccessCards)
        {
            target.QuickAccessCards.Add(card);
        }

        target.OverviewCards.Clear();
        foreach (var card in source.OverviewCards)
        {
            target.OverviewCards.Add(card);
        }

        target.GettingStartedItems.Clear();
        foreach (var item in source.GettingStartedItems)
        {
            target.GettingStartedItems.Add(item);
        }
    }
}
