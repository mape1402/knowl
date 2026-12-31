using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Zoorce.Web.UI.Layout;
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
        if (!services.Any(service => service.ImplementationType == typeof(KnOwlDefaultShellConfiguration)))
            services.Insert(0, ServiceDescriptor.Singleton<IConfigureOptions<ZoorceShellOptions>, KnOwlDefaultShellConfiguration>());
        services.AddHttpContextAccessor();
        services.TryAddScoped<KnOwlActionVisibility>();
        services.TryAddScoped<KnOwl.Contracts.Authorization.KnOwlResourceVisibility>();
        services.TryAddScoped<KnOwlPageAuthorizationFilter>();
        services.TryAddEnumerable(ServiceDescriptor.Transient<IConfigureOptions<Microsoft.AspNetCore.Mvc.MvcOptions>, KnOwlAuthorizationMvcOptions>());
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
