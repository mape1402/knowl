using System.Security.Claims;
using KnOwl.WebUI.Shell;
using KnOwl.WolfAuth;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Zoorce.Web.UI.Abstractions.UserContext;

namespace KnOwl.Tests;

/// <summary>Verifies the optional shared identity adapter without changing host authentication.</summary>
public sealed class SharedUserMenuTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Guest_menu_does_not_claim_authentication_or_offer_logout(bool enabled, bool authenticated)
    {
        using var provider = CreateServices(enabled).BuildServiceProvider();
        using var scope = provider.CreateScope();
        SetPrincipal(scope.ServiceProvider, authenticated, new Claim("name", "Test user"));
        var profile = scope.ServiceProvider.GetRequiredService<IUserMenuProvider>().GetCurrentUser()!;
        Assert.Equal("Guest", profile.DisplayName);
        Assert.Equal("Not signed in", profile.Email);
        var action = Assert.Single(profile.Actions!);
        Assert.Equal(enabled ? "Sign in" : "Session information", action.Text);
        Assert.Equal(enabled ? "/auth/login" : "#knowl-guest-session", action.Url);
    }

    [Fact]
    public void Configured_logout_route_and_parameter_include_path_base()
    {
        var services = CreateServices(true);
        services.Configure<KnOwlWolfAuthOptions>(options => { options.LogoutPath = "/session/end"; options.ReturnUrlParameter = "next"; });
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        SetPrincipal(scope.ServiceProvider, true, new Claim("name", "Friendly name"), new Claim("preferred_username", "person@example.test"));
        var context = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext!;
        context.Request.PathBase = "/tenant";
        var profile = scope.ServiceProvider.GetRequiredService<IUserMenuProvider>().GetCurrentUser()!;
        Assert.Equal("/tenant/session/end?next=%2Ftenant%2F", Assert.Single(profile.Actions!).Url);
    }

    [Theory]
    [InlineData("name", "preferred_username")]
    [InlineData(ClaimTypes.Name, "upn")]
    [InlineData(ClaimTypes.Name, ClaimTypes.Email)]
    [InlineData(ClaimTypes.Name, "email")]
    public void Existing_name_and_email_claims_remain_visible(string nameClaim, string emailClaim)
    {
        using var provider = CreateServices(true).BuildServiceProvider();
        using var scope = provider.CreateScope();
        SetPrincipal(scope.ServiceProvider, true, new Claim(nameClaim, "Friendly name"), new Claim(emailClaim, "person@example.test"));
        var profile = scope.ServiceProvider.GetRequiredService<IUserMenuProvider>().GetCurrentUser()!;
        Assert.Equal("Friendly name", profile.DisplayName);
        Assert.Equal("person@example.test", profile.Email);
    }

    [Fact]
    public void Host_user_provider_is_preserved()
    {
        var services = new ServiceCollection();
        services.AddScoped<IUserMenuProvider, HostUserProvider>();
        services.AddKnOwlWebUIShell();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.IsType<HostUserProvider>(scope.ServiceProvider.GetRequiredService<IUserMenuProvider>());
    }

    private static ServiceCollection CreateServices(bool enabled)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.UseWolfAuth(options => options.Enabled = enabled);
        services.AddKnOwlWebUIShell();
        return services;
    }

    private static void SetPrincipal(IServiceProvider services, bool authenticated, params Claim[] claims)
        => services.GetRequiredService<IHttpContextAccessor>().HttpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "test" : null))
        };

    private sealed class HostUserProvider : IUserMenuProvider
    {
        public UserMenuProfile? GetCurrentUser() => null;
    }
}
