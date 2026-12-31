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
    public async Task AppliedDraftDetailDisplaysAssignedVersionAndRetainsSubmittedIdentity()
    {
        await using var app = await Start(); using var client = app.GetTestClient();
        Guid id;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var definition = new EventDefinition { Name = "Assigned review", Key = "assigned-review" };
            var version = new EventVersion { EventDefinitionId = definition.Id, VersionNumber = "1.2.3", Status = ContractVersionStatus.Deployed };
            var review = new ContractReview { Kind = ContractArtifactType.Event, DefinitionId = definition.Id, VersionId = version.Id,
                Name = definition.Name, ContractKey = definition.Key, VersionNumber = "", Decision = ContractReviewDecision.Approved,
                Application = ContractReviewApplication.Applied, PayloadSchemaJson = "{\"version\":\"Draft\"}" };
            id = review.Id;
            db.Events.Add(definition); db.EventVersions.Add(version); db.ContractReviews.Add(review);
            await db.SaveChangesAsync();
        }
        var html = await client.GetStringAsync($"/contracts/reviews/details/{id}");
        Assert.Contains("Assigned review", html);
        Assert.Contains("1.2.3</h1>", html);
        Assert.Contains("Draft (unnumbered)", html);
        using var verification = app.Services.CreateScope();
        var retained = await verification.ServiceProvider.GetRequiredService<KnOwlDbContext>().ContractReviews.FindAsync(id);
        Assert.Equal("", retained!.VersionNumber);
        Assert.Equal("{\"version\":\"Draft\"}", retained.PayloadSchemaJson);
    }

    [Fact]
    public async Task EmptyCatalogUsesCompactSearchWithoutAddedFilters()
    {
        await using var app = await Start(); using var client = app.GetTestClient();
        using var response = await client.GetAsync("/contracts/reviews");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("No matching reviews", html); Assert.DoesNotContain("data-z-select-clear", html);
        Assert.DoesNotContain("<knowl-field", html); Assert.Contains("data-catalog-sentinel", html);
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
        Assert.Contains("Retained review", html); Assert.DoesNotContain("knowl-review-filter-panel", html);
        Assert.Contains(">Pending</span>", html);
        using var detail = await client.GetAsync($"/contracts/reviews/details/{id}");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        Assert.Contains("source version is unavailable", await detail.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task InfiniteCatalogPartialReturnsTheNextBlockWithoutRepeatingTheFirst()
    {
        await using var app = await Start(); using var client = app.GetTestClient();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            for (var index = 0; index < 61; index++) db.ContractReviews.Add(new ContractReview
            {
                Kind = ContractArtifactType.Event, Name = $"Block review {index:D2}", ContractKey = $"block-{index:D2}",
                VersionId = Guid.NewGuid(), VersionNumber = "1.0.0", RequestedBy = "Qualification",
                RequestedAtUtc = new DateTime(2026, 12, 17, 0, 0, 0, DateTimeKind.Utc).AddMinutes(index)
            });
            await db.SaveChangesAsync();
        }
        var identities = new HashSet<string>();
        foreach (var page in new[] { 1, 2, 3 })
        {
            using var response = await client.GetAsync($"/contracts/reviews?handler=Items&pageNumber={page}&sort=Requested&descending=true");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("61", Assert.Single(response.Headers.GetValues("X-KnOwl-Catalog-Total")));
            var html = await response.Content.ReadAsStringAsync();
            Assert.DoesNotContain("zoorce-sidebar", html);
            var matches = System.Text.RegularExpressions.Regex.Matches(html, "data-catalog-id=\"([^\"]+)\"");
            Assert.Equal(page == 3 ? 11 : 25, matches.Count);
            foreach (System.Text.RegularExpressions.Match match in matches) Assert.True(identities.Add(match.Groups[1].Value));
        }
        Assert.Equal(61, identities.Count);
    }

    private static async Task<WebApplication> Start()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "QA" });
        builder.Services.AddKnOwlFixtureAuthorization();
        builder.WebHost.UseTestServer();
        builder.Services.AddRazorPages().AddApplicationPart(typeof(KnOwl.ControlPlane.WebUI.Pages.Contracts.Reviews.IndexModel).Assembly);
        builder.Services.AddKnOwlControlPlaneWebUI(); builder.Services.AddKnOwlControlPlaneApplication();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(options => options.UseInMemoryDatabase(database));
        var app = builder.Build(); app.MapRazorPages(); await app.StartAsync(); return app;
    }
}
