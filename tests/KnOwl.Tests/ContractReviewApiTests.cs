using System.Net;
using System.Net.Http.Json;
using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Application.Distribution;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Distribution;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KnOwl.Tests;

/// <summary>Verifies real HTTP binding and guarded compatibility for the Reviews API.</summary>
public sealed class ContractReviewApiTests
{
    [Fact]
    public async Task RequestApproveApplyUsesServerActorAndIndependentStates()
    {
        using var host = await Host(); using var client = host.GetTestClient(); var id = await Seed(host);
        var response = await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/events/{id}", new RequestContractReview(ContractReviewOperation.Publish));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var request = (await response.Content.ReadFromJsonAsync<ContractReview>())!;
        Assert.Equal("Unauthenticated API caller", request.RequestedBy);
        var approvedResponse = await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/{request.Id}/actions", new ActOnContractReview(request.Revision, "approve", "Approved via API"));
        var approved = (await approvedResponse.Content.ReadFromJsonAsync<ContractReview>())!;
        Assert.Equal(ContractReviewDecision.Approved, approved.Decision); Assert.Equal(ContractReviewApplication.Pending, approved.Application);
        using (var scope = host.Services.CreateScope()) Assert.Empty(scope.ServiceProvider.GetRequiredService<KnOwlDbContext>().ContractArtifacts);
        var appliedResponse = await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/{request.Id}/actions", new ActOnContractReview(approved.Revision, "apply"));
        Assert.Equal(HttpStatusCode.OK, appliedResponse.StatusCode);
        var applied = (await appliedResponse.Content.ReadFromJsonAsync<ContractReview>())!;
        Assert.Equal(ContractReviewApplication.Applied, applied.Application); Assert.NotNull(applied.ResultArtifactId);
    }

    [Fact]
    public async Task StaleActionReturnsConflictAndRetainsNewerDecision()
    {
        using var host = await Host(); using var client = host.GetTestClient(); var id = await Seed(host);
        var request = (await (await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/events/{id}", new RequestContractReview(ContractReviewOperation.Publish))).Content.ReadFromJsonAsync<ContractReview>())!;
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/{request.Id}/actions", new ActOnContractReview(0, "approve"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/{request.Id}/actions", new ActOnContractReview(0, "reject"))).StatusCode);
        var stored = await client.GetFromJsonAsync<ContractReview>($"/api/v1/control-plane/reviews/{request.Id}");
        Assert.Equal(ContractReviewDecision.Approved, stored!.Decision);
    }

    [Fact]
    public async Task CatalogBindsFiltersAndVersionHistory()
    {
        using var host = await Host(); using var client = host.GetTestClient(); var id = await Seed(host);
        await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/events/{id}", new RequestContractReview(ContractReviewOperation.Publish));
        var page = await client.GetFromJsonAsync<ContractReviewPage>($"/api/v1/control-plane/reviews/?kind=Event&versionId={id}&decision=Pending&application=Pending&operation=Publish&page=1&pageSize=1&search=api");
        Assert.Equal(1, page!.Total); Assert.Single(page.Items); Assert.Equal(1, page.PageSize);
    }

    [Fact]
    public async Task UnknownReviewReturnsNotFound()
    {
        using var host = await Host(); using var client = host.GetTestClient();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/control-plane/reviews/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/{Guid.NewGuid()}/actions", new ActOnContractReview(0, "approve"))).StatusCode);
    }

    [Fact]
    public async Task LegacyBuildCannotPublishApprovedVersion()
    {
        using var host = await Host(); using var client = host.GetTestClient(); var id = await Seed(host, ContractVersionStatus.Approved);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsync($"/api/v1/control-plane/artifacts/events/{id}/build", null)).StatusCode);
        using var scope = host.Services.CreateScope(); Assert.Empty(scope.ServiceProvider.GetRequiredService<KnOwlDbContext>().ContractArtifacts);
    }

    private static async Task<IHost> Host()
    {
        var database = Guid.NewGuid().ToString();
        return await new HostBuilder().ConfigureWebHost(web => web.UseTestServer().ConfigureServices(services =>
        {
            services.AddKnOwlFixtureAuthorization();
            services.AddRouting();
            services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(database));
            services.AddKnOwlControlPlaneDistributionStorageEntityFramework();
            services.AddKnOwlControlPlaneApplication(); services.AddKnOwlControlPlaneDistributionApplication();
        }).Configure(app => { app.UseRouting(); app.UseEndpoints(endpoints => endpoints.MapKnOwlControlPlaneApi()); })).StartAsync();
    }

    private static async Task<Guid> Seed(IHost host, ContractVersionStatus status = ContractVersionStatus.Draft)
    {
        using var scope = host.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var parent = new EventDefinition { Name = "API contract", Key = "api-contract" };
        var version = new EventVersion { EventDefinitionId = parent.Id, VersionNumber = "1.2.3", PayloadSchemaJson = "{}", Status = status };
        db.Events.Add(parent); db.EventVersions.Add(version); await db.SaveChangesAsync(); return version.Id;
    }
}
