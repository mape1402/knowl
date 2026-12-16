using System.Net;
using KnOwl.WebUI.Shell;
using KnOwl.WolfAuth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

/// <summary>Qualifies the shared login view with host routes, optional UI and renderer replacement.</summary>
public sealed class SharedLoginPresentationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Shared_sign_in_renders_in_either_registration_order(bool uiFirst)
    {
        await using var fixture = await Start(uiFirst);
        var html = await fixture.Client.GetStringAsync("/session/login?next=/secure%3Fx%3D1");
        Assert.Contains("z-signin", html);
        Assert.Contains("Tenant contracts", html);
        Assert.Contains("Continue with your account.", html);
        Assert.Contains("Enter workspace", html);
        Assert.Contains("/session/challenge?next=%2Fsecure%3Fx%3D1", html);
        Assert.Contains("Zoorce.Web.UI.Layout/css/zoorce-sign-in.css", html);
        Assert.DoesNotContain("z-app-sidebar", html);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Host_renderer_wins_before_or_after_ui_registration(bool customFirst)
    {
        await using var fixture = await Start(customFirst: customFirst);
        Assert.Equal("host-owned login", await fixture.Client.GetStringAsync("/session/login"));
    }

    [Fact]
    public async Task Host_owned_login_endpoint_is_preserved()
    {
        await using var fixture = await Start(mapLogin: false);
        Assert.Equal("host endpoint", await fixture.Client.GetStringAsync("/session/login"));
    }

    [Fact]
    public async Task Path_base_is_applied_to_challenge_and_shared_assets()
    {
        await using var fixture = await Start(pathBase: "/tenant");
        var html = await fixture.Client.GetStringAsync("/tenant/session/login?next=/tenant/secure");
        Assert.Contains("href=\"/tenant/session/challenge?next=%2Ftenant%2Fsecure\"", html);
        Assert.Contains("/tenant/_content/Zoorce.Web.UI/css/zoorce.css", html);
    }

    [Theory]
    [InlineData("https://example.test")]
    [InlineData("//example.test")]
    public async Task Shared_login_uses_existing_external_return_fallback(string returnUrl)
    {
        await using var fixture = await Start();
        var html = await fixture.Client.GetStringAsync("/session/login?next=" + Uri.EscapeDataString(returnUrl));
        Assert.Contains("/session/challenge?next=%2F", html);
        Assert.DoesNotContain("example.test", html);
    }

    [Fact]
    public async Task Disabled_authentication_does_not_map_login_even_with_ui_registered()
    {
        await using var fixture = await Start(enabled: false);
        using var response = await fixture.Client.GetAsync("/session/login");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void Headless_authentication_has_no_shared_ui_dependency()
    {
        var services = new ServiceCollection();
        services.UseWolfAuth();
        Assert.DoesNotContain(typeof(IKnOwlLoginPageRenderer).Assembly.GetReferencedAssemblies(),
            assembly => assembly.Name!.StartsWith("Zoorce", StringComparison.Ordinal) || assembly.Name == "KnOwl.WebUI.Shell");
        Assert.DoesNotContain(services, descriptor => descriptor.ImplementationType == typeof(KnOwlLoginPageRenderer));
    }

    private static async Task<LoginFixture> Start(bool uiFirst = false, bool? customFirst = null,
        bool mapLogin = true, bool enabled = true, string? pathBase = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication("test").AddCookie("test");
        builder.Services.AddAuthorization();
        if (customFirst == true) builder.Services.AddSingleton<IKnOwlLoginPageRenderer, HostRenderer>();
        if (uiFirst) builder.Services.AddKnOwlWebUIShell();
        builder.Services.UseWolfAuth(options =>
        {
            options.Enabled = enabled;
            options.ApplicationName = "Tenant contracts";
            options.Subtitle = "Continue with your account.";
            options.LoginButtonText = "Enter workspace";
            options.LoginPath = "/session/login";
            options.ChallengePath = "/session/challenge";
            options.ReturnUrlParameter = "next";
            options.MapLoginEndpoint = mapLogin;
        });
        if (!uiFirst) builder.Services.AddKnOwlWebUIShell();
        if (customFirst == false) builder.Services.AddSingleton<IKnOwlLoginPageRenderer, HostRenderer>();
        var app = builder.Build();
        if (pathBase is not null) app.UsePathBase(pathBase);
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapKnOwlWolfAuthEndpoints();
        if (!mapLogin) app.MapGet("/session/login", () => "host endpoint").AllowAnonymous();
        await app.StartAsync();
        return new LoginFixture(app, app.GetTestClient());
    }

    private sealed class HostRenderer : IKnOwlLoginPageRenderer
    {
        public IResult Render(HttpContext context, KnOwlWolfAuthOptions options) => Results.Text("host-owned login");
    }

    private sealed class LoginFixture(WebApplication app, HttpClient client) : IAsyncDisposable
    {
        public HttpClient Client { get; } = client;
        public async ValueTask DisposeAsync() { Client.Dispose(); await app.DisposeAsync(); }
    }
}
