using Microsoft.Extensions.DependencyInjection;
using KnOwl.WolfAuth;
using KnOwl.WebUI.Shell.Forms;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Zoorce.Web.UI;
using Zoorce.Web.UI.Abstractions.UserContext;

namespace KnOwl.WebUI.Shell;

/// <summary>Registers shared presentation dependencies for KnOwl web UI compositions.</summary>
public static class KnOwlShellServiceCollectionExtensions
{
    /// <summary>Adds the shared Zoorce components without adding UI dependencies to headless modules.</summary>
    public static IServiceCollection AddKnOwlWebUIShell(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddHttpContextAccessor();
        services.AddOptions<KnOwlWolfAuthOptions>();
        services.TryAddSingleton<KnOwlThemeColorResolver>();
        services.TryAddScoped<KnOwlTopBarNavigationResolver>();
        services.TryAddSingleton<KnOwlFormFieldFactory>();
        services.TryAddScoped<IUserMenuProvider, KnOwlUserMenuProvider>();
        services.TryAddKnOwlLoginPageRenderer<KnOwlLoginPageRenderer>();
        services.AddRazorPages().AddApplicationPart(typeof(KnOwlShellServiceCollectionExtensions).Assembly).AddZoorceWebUI();
        return services;
    }
}
