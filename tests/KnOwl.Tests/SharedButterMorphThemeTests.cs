using ButterMorph.Web.Razor;
using KnOwl.ControlPlane.WebUI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Zoorce.Web.UI.Layout;
using Zoorce.Web.UI.Theming;

namespace KnOwl.Tests;

/// <summary>Verifies that embedded designers consume the resolved shared palette through real DI.</summary>
public sealed class SharedButterMorphThemeTests
{
    [Fact]
    public void Designer_header_follows_blue_preset_in_both_modes()
    {
        using var provider = Create(_ => { });
        var shell = provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value;
        var designer = provider.GetRequiredService<IOptions<ButterMorphRazorDesignerOptions>>().Value;
        Assert.Equal("#0369a1", designer.Theme.Light.SidebarBrandBackgroundColor);
        Assert.Equal(shell.Dark.Primary, designer.Theme.Dark.SidebarBrandBackgroundColor);
    }

    [Fact]
    public void Designer_uses_shared_semantic_danger_and_default_mode()
    {
        using var provider = Create(theme => theme.Mode = KnOwlThemeMode.Dark);
        var shell = provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value;
        var designer = provider.GetRequiredService<IOptions<ButterMorphRazorDesignerOptions>>().Value;
        Assert.Equal(ButterMorphDesignerThemeMode.Dark, designer.Theme.DefaultMode);
        Assert.Equal(shell.Light.Danger, designer.Theme.Light.DangerColor);
        Assert.Equal(shell.Dark.Danger, designer.Theme.Dark.DangerColor);
        Assert.Equal(shell.Dark.Canvas, designer.Theme.Dark.BackgroundColor);
    }

    [Fact]
    public void Designer_retains_independent_host_palettes_and_branding()
    {
        using var provider = Create(theme =>
        {
            theme.Light.PrimaryColor = "#123456";
            theme.Dark.PrimaryColor = "#abcdef";
            theme.Dark.SidebarBrandBackgroundColor = "#102030";
        });
        var designer = provider.GetRequiredService<IOptions<ButterMorphRazorDesignerOptions>>().Value;
        Assert.Equal("#123456", designer.Theme.Light.PrimaryColor);
        Assert.Equal("#abcdef", designer.Theme.Dark.PrimaryColor);
        Assert.Equal("#102030", designer.Theme.Dark.SidebarBrandBackgroundColor);
    }

    [Fact]
    public void Invalid_legacy_color_uses_the_same_resolved_fallback_as_the_shell()
    {
        using var provider = Create(theme => theme.Light.PrimaryColor = "red;display:none");
        var shell = provider.GetRequiredService<IOptions<ZoorceShellOptions>>().Value;
        var designer = provider.GetRequiredService<IOptions<ButterMorphRazorDesignerOptions>>().Value;
        Assert.Equal(shell.Light.Primary, designer.Theme.Light.PrimaryColor);
        Assert.DoesNotContain(";", designer.Theme.Light.PrimaryColor);
    }

    [Fact]
    public void Designer_respects_shared_host_post_configuration_without_changing_session_contracts()
    {
        var services = Services(_ => { });
        services.PostConfigure<ZoorceShellOptions>(shell => shell.Light.Danger = "#a10000");
        services.Configure<ButterMorphRazorDesignerOptions>(designer => designer.ContextQueryParameter = "hostContext");
        using var provider = services.BuildServiceProvider();
        var designer = provider.GetRequiredService<IOptions<ButterMorphRazorDesignerOptions>>().Value;
        Assert.Equal("#a10000", designer.Theme.Light.DangerColor);
        Assert.Equal("hostContext", designer.ContextQueryParameter);
        Assert.Equal("popup", designer.PopupQueryParameter);
        Assert.True(designer.UseHostPreload);
    }

    private ServiceProvider Create(Action<KnOwlControlPlaneThemeOptions> configure)
        => Services(configure).BuildServiceProvider();

    private ServiceCollection Services(Action<KnOwlControlPlaneThemeOptions> configure)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddKnOwlControlPlaneWebUI(configure);
        return services;
    }
}
