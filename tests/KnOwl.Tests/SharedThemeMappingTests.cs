using KnOwl.ControlPlane.WebUI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Zoorce.Web.UI.Layout;
using Zoorce.Web.UI.Theming;
using RuntimeUi = KnOwl.Runtime.WebUI;

namespace KnOwl.Tests;

/// <summary>Verifies palette defaults and explicit host-color precedence through real DI configuration.</summary>
public sealed class SharedThemeMappingTests
{
    [Fact]
    public void Control_plane_defaults_use_the_shared_blue_palette()
    {
        using var provider = ControlPlane(_ => { });
        var shell = provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value;
        Assert.Equal("#0369a1", shell.Light.Primary);
        Assert.Equal("#7dd3fc", shell.Dark.Primary);
    }

    [Fact]
    public void Explicit_old_default_colors_remain_host_overrides()
    {
        using var provider = ControlPlane(theme => theme.PrimaryColor = "#7c3aed");
        var shell = provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value;
        Assert.Equal("#7c3aed", shell.Light.Primary);
        Assert.Equal("#7c3aed", shell.Dark.Primary);
    }

    [Fact]
    public void Light_and_dark_host_colors_remain_independent()
    {
        using var provider = ControlPlane(theme =>
        {
            theme.Light.PrimaryColor = "#112233";
            theme.Dark.PrimaryColor = "#aabbcc";
        });
        var shell = provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value;
        Assert.Equal("#112233", shell.Light.Primary);
        Assert.Equal("#aabbcc", shell.Dark.Primary);
    }

    [Fact]
    public void Invalid_host_colors_use_the_shared_default()
    {
        using var provider = ControlPlane(theme => theme.Light.PrimaryColor = "red; display:none");
        var shell = provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value;
        Assert.Equal("#0369a1", shell.Light.Primary);
    }

    [Fact]
    public void Runtime_preserves_host_code_palette()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        RuntimeUi.ServiceCollectionExtensions.AddKnOwlRuntimeWebUI(services, theme =>
        {
            theme.Dark.CodeBackgroundColor = "#010203";
            theme.Dark.CodeTextColor = "#fafafa";
        });
        using var provider = services.BuildServiceProvider();
        var shell = provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value;
        Assert.Equal("#010203", shell.Dark.CodeCanvas);
        Assert.Equal("#fafafa", shell.Dark.CodeText);
    }

    [Theory]
    [InlineData("#ffffff", "#04100b")]
    [InlineData("#000000", "#ffffff")]
    public void Host_accent_has_a_readable_shared_foreground(string accent, string foreground)
    {
        using var provider = ControlPlane(theme => theme.PrimaryColor = accent);
        Assert.Equal(foreground, provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value.Light.PrimaryForeground);
    }

    [Fact]
    public void StandaloneDocumentationUsesTheSameBlueDefault()
    {
        var services = new ServiceCollection(); services.AddLogging();
        KnOwl.Documentation.WebUI.ServiceCollectionExtensions.AddKnOwlDocumentationWebUI(services);
        using var provider = services.BuildServiceProvider();
        Assert.Equal("#0369a1", provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value.Light.Primary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DocumentationRegistrationOrderPreservesExplicitHostColors(bool documentationFirst)
    {
        var services = new ServiceCollection(); services.AddLogging();
        if (documentationFirst) KnOwl.Documentation.WebUI.ServiceCollectionExtensions.AddKnOwlDocumentationWebUI(services);
        services.AddKnOwlControlPlaneWebUI(theme => theme.PrimaryColor = "#123456");
        if (!documentationFirst) KnOwl.Documentation.WebUI.ServiceCollectionExtensions.AddKnOwlDocumentationWebUI(services);
        using var provider = services.BuildServiceProvider();
        Assert.Equal("#123456", provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value.Light.Primary);
    }

    private ServiceProvider ControlPlane(Action<KnOwlControlPlaneThemeOptions> configure)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKnOwlControlPlaneWebUI(configure);
        return services.BuildServiceProvider();
    }
}
