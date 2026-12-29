using System.Net;
using System.Net.Http.Json;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.Documentation;
using KnOwl.Documentation.Storage.EntityFramework;
using KnOwl.Documentation.Storage.EntityFramework.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

public sealed class BackendMapDocumentationApiTests
{
    [Fact]
    public async Task ExplicitExistingDocumentationVersionIsLinkedWithoutGuessing()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var mapDbName = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(mapDbName));
        var docsDbName = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlDocumentationStorageEntityFramework(o => o.UseInMemoryDatabase(docsDbName));
        await using var app = builder.Build();
        app.MapKnOwlControlPlaneApi();
        await app.StartAsync();
        using (var scope = app.Services.CreateScope())
        {
            var docs = scope.ServiceProvider.GetRequiredService<KnOwlDocumentationDbContext>();
            var space = new DocumentationSpace { Key = "sales", Name = "Sales" };
            var topic = new DocumentationTopic { Key = "operations", Name = "Operations" };
            var page = new DocumentationPage { Key = "orders", Title = "Orders" };
            page.Versions.Add(new DocumentationPageVersion { VersionNumber = "1", ContentHash = "abc" });
            topic.Pages.Add(page); space.Topics.Add(topic); docs.Spaces.Add(space);
            await docs.SaveChangesAsync();
        }
        using var http = app.GetTestClient();
        const string path = "/api/v1/control-plane/registry";
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync(path + "/map/orchestrations", new RegisterBackendMapOrchestrationRequest("orders", "1", "team"))).StatusCode);
        var query = new BackendMapQuery(BackendMapNodeKind.Orchestration, "orders", "1", "team");
        var reference = new BackendMapDocumentationReference("sales", "operations", "orders", "1");
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsJsonAsync(path + "/map/documentation", new LinkBackendMapDocumentationRequest(query, reference with { VersionNumber = "missing" }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync(path + "/map/documentation", new LinkBackendMapDocumentationRequest(query, reference with { VersionNumber = "latest" }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync(path + "/map/documentation", new LinkBackendMapDocumentationRequest(query, reference with { PageKey = "../orders" }))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(path + "/map/documentation", new LinkBackendMapDocumentationRequest(query with { OwnerTeam = "wrong" }, reference))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync(path + "/map/documentation", new LinkBackendMapDocumentationRequest(query, reference))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(path + "/map/documentation", new LinkBackendMapDocumentationRequest(query, reference))).StatusCode);
        var graph = await http.GetFromJsonAsync<BackendMapGraph>(path + "/map/orchestration/orders/versions/1?ownerTeam=team");
        Assert.Equal(reference, graph!.Root.Documentation);
        Assert.Equal(reference, Assert.Single(graph.Nodes).Documentation);
    }

    [Fact]
    public async Task MissingDocumentationProviderDoesNotCreateAnUnverifiedAssociation()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi(); await app.StartAsync();
        var request = new LinkBackendMapDocumentationRequest(new(BackendMapNodeKind.Orchestration, "orders", "1", "team"), new("sales", "operations", "orders", "1"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await app.GetTestClient().PostAsJsonAsync("/api/v1/control-plane/registry/map/documentation", request)).StatusCode);
    }
}
