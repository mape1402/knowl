using System.Net;
using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using KnOwl.ControlPlane.WebUI;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

/// <summary>Renders the actual review Razor routes and their shared form components.</summary>
public sealed class ContractReviewRouteTests
{
    [Fact]
    public async Task EmptyCatalogRendersClearableAllFilters()
    {
        await using var app = await Start(); using var client = app.GetTestClient();
        using var response = await client.GetAsync("/contracts/reviews");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("No matching reviews", html); Assert.Contains("data-z-select-clear", html);
        Assert.DoesNotContain("<knowl-field", html); Assert.Contains(">All</span>", html);
    }

    [Fact]
    public async Task FilteredCatalogAndMissingSourceDetailRetainSubmittedContext()
    {
        await using var app = await Start(); using var client = app.GetTestClient(); Guid id;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var review = new ContractReview { Kind = ContractArtifactType.Event, Name = "Retained review", ContractKey = "retained",
                VersionId = Guid.NewGuid(), VersionNumber = "1.0.0", RequestedBy = "Reviewer", RequestedAtUtc = DateTime.UtcNow };
            id = review.Id; db.ContractReviews.Add(review); await db.SaveChangesAsync();
        }
        using var catalog = await client.GetAsync("/contracts/reviews?Kind=Event&Decision=Pending&Application=Pending&Operation=Publish&Search=retained");
        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        var html = await catalog.Content.ReadAsStringAsync();
        Assert.Contains("Retained review", html); Assert.Contains("is-selected", html);
        Assert.Contains(">Pending</span>", html);
        using var detail = await client.GetAsync($"/contracts/reviews/details/{id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Contains("source version is unavailable", await detail.Content.ReadAsStringAsync());
    }

    private static async Task<WebApplication> Start()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "QA" });
        builder.WebHost.UseTestServer();
        builder.Services.AddRazorPages().AddApplicationPart(typeof(KnOwl.ControlPlane.WebUI.Pages.Contracts.Reviews.IndexModel).Assembly);
        builder.Services.AddKnOwlControlPlaneWebUI(); builder.Services.AddKnOwlControlPlaneApplication();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(options => options.UseInMemoryDatabase(database));
        var app = builder.Build(); app.MapRazorPages(); await app.StartAsync(); return app;
    }
}
