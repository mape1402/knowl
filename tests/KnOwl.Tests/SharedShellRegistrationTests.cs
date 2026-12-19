using KnOwl.ControlPlane.WebUI;
using KnOwl.ControlPlane.WebUI.Navigation;
using KnOwl.Documentation.WebUI;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Zoorce.Web.UI.Abstractions.Navigation;
using Zoorce.Web.UI.Layout;
using Zoorce.Web.UI.Theming;
using RuntimeUi = KnOwl.Runtime.WebUI;

namespace KnOwl.Tests;

/// <summary>Verifies shared component discovery and preservation of host navigation/options.</summary>
public sealed class SharedShellRegistrationTests
{
    [Fact]
    public void Api_overview_matches_only_its_exact_route()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKnOwlControlPlaneWebUI();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var apis = Assert.Single(scope.ServiceProvider.GetRequiredService<INavigationProvider>().GetItems(), item => item.Text == "APIs");
        Assert.Equal(NavigationMatchMode.Exact, Assert.Single(apis.Children!, item => item.Text == "Overview").MatchMode);
    }

    [Fact]
    public void Documentation_registration_preserves_the_composed_host_branding()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKnOwlControlPlaneWebUI(theme => theme.Title = "Documentation host");
        services.AddKnOwlDocumentationWebUI();
        using var provider = services.BuildServiceProvider();
        Assert.Equal("Documentation host", provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value.ApplicationName);
        Assert.NotNull(provider.GetRequiredService<KnOwl.WebUI.Shell.Forms.KnOwlFormFieldFactory>());
    }

    [Fact]
    public void Control_plane_registration_preserves_host_branding_and_home()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKnOwlControlPlaneWebUI(
            theme => { theme.Title = "Company contracts"; theme.IconImageUrl = "/company.svg"; theme.Mode = KnOwlThemeMode.Dark; },
            home => home.Path = "/company/home");
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value;
        Assert.Equal("Company contracts", options.ApplicationName);
        Assert.Equal("~/company/home", options.HomeUrl);
        Assert.Equal("/company.svg", options.BrandImageUrl);
        Assert.Equal(ZoorceThemeMode.Dark, options.DefaultTheme);
        Assert.False(options.ShowSidebarStatus);
    }

    [Fact]
    public void Control_plane_navigation_preserves_request_scoped_menu_customization()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKnOwlControlPlaneWebUI();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var context = new DefaultHttpContext();
        context.Request.PathBase = "/tenant";
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        scope.ServiceProvider.GetRequiredService<IMenuService>().Items.Add(new MenuItem { Text = "Host report", Url = "/reports" });
        var items = scope.ServiceProvider.GetRequiredService<INavigationProvider>().GetItems();
        var report = Assert.Single(items, item => item.Text == "Host report");
        Assert.Equal("/tenant/reports", report.Url);
        Assert.Contains("/reports", report.GetActiveUrls());
    }

    [Fact]
    public void Runtime_registration_retains_its_three_existing_destinations()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        RuntimeUi.ServiceCollectionExtensions.AddKnOwlRuntimeWebUI(services, configureHome: home => home.Path = "/operations");
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var items = scope.ServiceProvider.GetRequiredService<INavigationProvider>().GetItems();
        Assert.Equal(["/operations", "/Artifacts", "/ControlPlanes"], items.Select(item => item.Url));
    }

    [Fact]
    public void Ui_registration_discovers_shared_component_application_parts()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKnOwlControlPlaneWebUI();
        using var provider = services.BuildServiceProvider();
        var parts = provider.GetRequiredService<ApplicationPartManager>().ApplicationParts;
        Assert.Contains(parts, part => part.Name == "Zoorce.Web.UI.Layout");
        Assert.Contains(parts, part => part.Name == "Zoorce.Web.UI.Foundation");
    }

    [Fact]
    public void Ui_registration_preserves_an_explicit_host_navigation_provider()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<INavigationProvider, HostNavigationProvider>();
        services.AddKnOwlControlPlaneWebUI();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<HostNavigationProvider>(scope.ServiceProvider.GetRequiredService<INavigationProvider>());
    }

    private sealed class HostNavigationProvider : INavigationProvider
    {
        public IReadOnlyList<NavigationItem> GetItems() => [];
    }
}
