using System.Net;
using KnOwl.ControlPlane.WebUI;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Storage.EntityFramework;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Tests;

/// <summary>Verifies browser recovery navigation and unchanged API failure semantics.</summary>
public sealed class BrowserStatusPageTests
{
    [Theory]
    [InlineData("/Contracts/Reviews/Details/not-a-guid")]
    [InlineData("/Contracts/Reviews/Details/4ede9b26-d436-4ff9-bb7b-450390cbb910")]
    public async Task MissingReviewKeepsShellAndNotFoundStatus(string path)
    {
        await using var app = await Start();
        using var response = await app.GetTestClient().GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("zoorce-sidebar", html);
        Assert.Contains("Page not found", html);
        Assert.Contains("Open Reviews", html);
    }

    [Fact]
    public async Task MissingApiDoesNotReturnTheBrowserShell()
    {
        await using var app = await Start();
        using var response = await app.GetTestClient().GetAsync("/api/missing");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(string.Empty, await response.Content.ReadAsStringAsync());
    }

    private async Task<WebApplication> Start()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "QA" });
        builder.Services.AddKnOwlFixtureAuthorization();
        builder.WebHost.UseTestServer();
        builder.Services.AddRazorPages().AddApplicationPart(typeof(KnOwl.ControlPlane.WebUI.Pages.StatusModel).Assembly);
        builder.Services.AddKnOwlControlPlaneWebUI();
        builder.Services.AddKnOwlControlPlaneApplication();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(options => options.UseInMemoryDatabase(database));
        var app = builder.Build();
        app.UseKnOwlBrowserStatusPages();
        app.UseRouting();
        app.MapRazorPages();
        await app.StartAsync();
        return app;
    }
}
