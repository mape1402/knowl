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
        builder.Services.AddKnOwlFixtureAuthorization();
        builder.WebHost.UseTestServer();
        var mapDbName = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(mapDbName));
        var docsDbName = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlDocumentationStorageEntityFramework(o => o.UseInMemoryDatabase(docsDbName));
        await using var app = builder.Build();
        app.MapKnOwlControlPlaneApi();
        await app.StartAsync();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        using (var scope = app.Services.CreateScope())
        {
            var docs = scope.ServiceProvider.GetRequiredService<KnOwlDocumentationDbContext>();
            var space = new DocumentationSpace { Key = "sales", Name = "Sales" };
            var topic = new DocumentationTopic { Key = "operations", Name = "Operations" };
            var page = new DocumentationPage { Key = "orders", Title = "Orders" };
            page.Versions.Add(new DocumentationPageVersion { Id = first, VersionNumber = "1", ContentHash = "abc" });
            page.Versions.Add(new DocumentationPageVersion { Id = second, VersionNumber = "2", ContentHash = "def" });
            topic.Pages.Add(page); space.Topics.Add(topic); docs.Spaces.Add(space);
            await docs.SaveChangesAsync();
        }
        using var http = app.GetTestClient();
        const string path = "/api/v1/control-plane/registry";
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync(path + "/map/orchestrations", new RegisterBackendMapOrchestrationRequest("orders", "1", "team"))).StatusCode);
        var query = new BackendMapQuery(BackendMapNodeKind.Orchestration, "orders", "1", "team");
        async Task<HttpStatusCode> Link(BackendMapQuery target, Guid id) =>
            (await http.PostAsJsonAsync(path + "/map/documentation", new LinkBackendMapDocumentationRequest(target, id))).StatusCode;
        Assert.Equal(HttpStatusCode.NotFound, await Link(query, Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.BadRequest, await Link(query, Guid.Empty));
        Assert.Equal(HttpStatusCode.Conflict, await Link(query with { OwnerTeam = "wrong" }, first));
        Assert.Equal(HttpStatusCode.NoContent, await Link(query, first));
        Assert.Equal(HttpStatusCode.Conflict, await Link(query, first));
        Assert.Equal(HttpStatusCode.NoContent, await Link(query, second));
        const string url = path + "/map/orchestration/orders/versions/";
        var graph = await http.GetFromJsonAsync<BackendMapGraph>(url + "1?ownerTeam=team");
        var refs = graph!.Root.Documentation;
        Assert.Equal(2, refs.Count);
        Assert.Contains(refs, doc => doc?.VersionId == first && doc.VersionNumber == "1");
        Assert.Contains(refs, doc => doc?.VersionId == second && doc.VersionNumber == "2");
        Assert.Equal(refs.ToArray(), Assert.Single(graph.Nodes).Documentation.ToArray());
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync(path + "/map/orchestrations", new RegisterBackendMapOrchestrationRequest("orders", "2", "team"))).StatusCode);
        Assert.Empty((await http.GetFromJsonAsync<BackendMapGraph>(url + "2?ownerTeam=team"))!.Root.Documentation);
        using (var scope = app.Services.CreateScope())
        {
            var docs = scope.ServiceProvider.GetRequiredService<KnOwlDocumentationDbContext>();
            docs.Remove(await docs.Set<DocumentationPageVersion>().SingleAsync(v => v.Id == first));
            await docs.SaveChangesAsync();
        }
        var remaining = (await http.GetFromJsonAsync<BackendMapGraph>(url + "1?ownerTeam=team"))!.Root.Documentation;
        Assert.Contains(remaining, doc => doc is null);
        Assert.Contains(remaining, doc => doc?.VersionId == second);
    }

    [Fact]
    public async Task MissingDocumentationProviderDoesNotCreateAnUnverifiedAssociation()
    {
        var builder = WebApplication.CreateBuilder();         builder.Services.AddKnOwlFixtureAuthorization();
builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi(); await app.StartAsync();
        var request = new LinkBackendMapDocumentationRequest(new(BackendMapNodeKind.Orchestration, "orders", "1", "team"), Guid.NewGuid());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await app.GetTestClient().PostAsJsonAsync("/api/v1/control-plane/registry/map/documentation", request)).StatusCode);
    }
}
