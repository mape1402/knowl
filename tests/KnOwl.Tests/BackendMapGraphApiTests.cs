using System.Net;
using System.Net.Http.Json;
using KnOwl.Contracts.Registry;
using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

public sealed class BackendMapGraphApiTests
{
    [Fact]
    public async Task RegisteredChildCallsReconcileWithoutChangingTheDesign()
    {
        var builder = WebApplication.CreateBuilder();         builder.Services.AddKnOwlFixtureAuthorization();
builder.WebHost.UseTestServer();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(database));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi(); await app.StartAsync();
        using var client = app.GetTestClient();
        const string map = "/api/v1/control-plane/registry/map";
        var parentResponse = await client.PostAsJsonAsync(map + "/orchestrations", new RegisterBackendMapOrchestrationRequest("parent", "1", "team"));
        var childResponse = await client.PostAsJsonAsync(map + "/orchestrations", new RegisterBackendMapOrchestrationRequest("child", "2", "child-team"));
        var parent = await parentResponse.Content.ReadFromJsonAsync<BackendMapNode>();
        var child = await childResponse.Content.ReadFromJsonAsync<BackendMapNode>();
        Assert.NotNull(parent); Assert.NotNull(child);
        var calls = $"{map}/orchestrations/{parent.Id.Id}/children";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(calls, new LinkBackendMapChildRequest(Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(calls, new LinkBackendMapChildRequest(child.Id.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(calls, new LinkBackendMapChildRequest(child.Id.Id))).StatusCode);
        var designed = await client.GetFromJsonAsync<BackendMapGraph>(map + "/orchestration/parent/versions/1?ownerTeam=team");
        Assert.NotNull(designed);
        var expected = new BackendMapEdge(parent.Id, BackendMapRelationKind.CallsChild, child.Id);
        Assert.Contains(expected, designed.Edges);
        var unknown = new BackendMapEdge(parent.Id, BackendMapRelationKind.CallsChild, new(BackendMapNodeKind.Orchestration, Guid.NewGuid()));
        var response = await client.PostAsJsonAsync(map + "/reconcile", new ReconcileRuntimeLineageRequest(new(BackendMapNodeKind.Orchestration, "parent", "1", "team"), [expected, unknown]));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var comparison = await response.Content.ReadFromJsonAsync<RuntimeLineageReconciliation>();
        Assert.NotNull(comparison);
        Assert.Equal(expected, Assert.Single(comparison.Matched));
        Assert.Contains(RuntimeLineageDriftKind.UnlinkedChild, Assert.Single(comparison.Drift).Reasons);
        var unchanged = await client.GetFromJsonAsync<BackendMapGraph>(map + "/orchestration/parent/versions/1?ownerTeam=team");
        Assert.NotNull(unchanged);
        Assert.Single(unchanged.Edges);
    }

    [Fact]
    public async Task PersistedInventoryIsAvailableThroughTheApiAndUnownedReferencesFailExplicitly()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddKnOwlFixtureAuthorization();
        builder.WebHost.UseTestServer();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(database));
        await using var app = builder.Build();
        app.MapKnOwlControlPlaneApi();
        await app.StartAsync();
        using var client = app.GetTestClient();
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var env = new RuntimeEnvironment { Code = "test", Name = "Test" };
        db.Add(env);
        var eventDefinition = new EventDefinition { Key = "placed", Versions = [new EventVersion { VersionNumber = "1" }] };
        db.Events.Add(eventDefinition);
        var commandDefinition = new CommandDefinition { Key = "reserve", Versions = [new CommandVersion { VersionNumber = "1" }] };
        db.Commands.Add(commandDefinition);
        await db.SaveChangesAsync();
        var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
        var context = await registry.RegisterBoundedContext("sales", "1", "domain", RegistryLifecycle.Active);
        var service = await registry.RegisterService(context.Id, "orders", "1", "team", RegistryLifecycle.Active, [env.Id]);
        await registry.AssignContractOwner(ContractArtifactType.Command, "reserve", "1", context.Id, service.Id);
        var operations = scope.ServiceProvider.GetRequiredService<IApiOperationRegistryRepository>();
        var operation = await operations.RegisterOperation(new ApiOperationRegistration(Guid.Empty, service.Id, "create", "1", "http", "POST", "/orders", null, new ApiOperationContract("command", "reserve", "1"), null, []));
        var apiMap = await client.GetFromJsonAsync<BackendMapGraph>("/api/v1/control-plane/registry/map/api/create/versions/1?ownerTeam=team");
        Assert.NotNull(apiMap);
        Assert.Equal(operation.Id, apiMap.Root.Id.Id);
        var commandMap = await client.GetFromJsonAsync<BackendMapGraph>("/api/v1/control-plane/registry/map/command/reserve/versions/1?ownerTeam=team");
        Assert.NotNull(commandMap);
        Assert.Equal(commandDefinition.Id, commandMap.Root.ContractDefinitionId);
        Assert.Equal(commandMap.Root.Id, apiMap.Root.RequestContractId);
        Assert.Contains(apiMap.Edges, edge => edge.From == apiMap.Root.Id &&
            edge.Relation == BackendMapRelationKind.DependsOn && edge.To == commandMap.Root.Id);
        await operations.RegisterOperation(new ApiOperationRegistration(Guid.Empty, service.Id, "lookup", "1",
            "http", "GET", "/orders", null, null, new ApiOperationContract("command", "reserve", "1"), []));
        var responseOnly = await client.GetFromJsonAsync<BackendMapGraph>("/api/v1/control-plane/registry/map/api/lookup/versions/1?ownerTeam=team");
        Assert.NotNull(responseOnly);
        Assert.Null(responseOnly.Root.RequestContractId);
        Assert.Contains(responseOnly.Edges, edge => edge.From == responseOnly.Root.Id && edge.To == commandMap.Root.Id);
        var caps = scope.ServiceProvider.GetRequiredService<ICapabilityRegistryRepository>();
        var capability = await caps.RegisterCapability("sell", "1", "product", "stable");
        await caps.AddProvider(capability.Id, service.Id);
        await caps.RegisterCapability("orphan", "1", "product", "stable");
        var orphan = await client.GetFromJsonAsync<BackendMapGraph>("/api/v1/control-plane/registry/map/capability/orphan/versions/1?ownerTeam=product");
        Assert.NotNull(orphan);
        Assert.Single(orphan.Nodes);
        Assert.Empty(orphan.Edges);
        const string serviceUrl = "/api/v1/control-plane/registry/map/service/orders/versions/1?ownerTeam=team";
        var map = await client.GetFromJsonAsync<BackendMapGraph>(serviceUrl);
        Assert.NotNull(map);
        Assert.Contains(map.Nodes, n => n.Id.Kind == BackendMapNodeKind.Capability && n.Key == "sell" && n.OwnerTeam == "product");
        Assert.Contains(map.Edges, e => e.Relation == BackendMapRelationKind.Provides && e.From.Id == service.Id && e.To.Id == capability.Id);
        var observed = new BackendMapEdge(new(BackendMapNodeKind.Orchestration, Guid.NewGuid()), BackendMapRelationKind.CallsChild,
            new(BackendMapNodeKind.Orchestration, Guid.NewGuid()));
        var compare = await client.PostAsJsonAsync("/api/v1/control-plane/registry/map/reconcile",
            new ReconcileRuntimeLineageRequest(new(BackendMapNodeKind.Service, "orders", "1", "team"), [observed]));
        Assert.Equal(HttpStatusCode.OK, compare.StatusCode);
        var comparison = await compare.Content.ReadFromJsonAsync<RuntimeLineageReconciliation>();
        Assert.NotNull(comparison);
        Assert.Contains(RuntimeLineageDriftKind.UnlinkedChild, Assert.Single(comparison.Drift).Reasons);
        var after = await client.GetFromJsonAsync<BackendMapGraph>(serviceUrl);
        Assert.NotNull(after);
        Assert.Equal(map.Nodes.Count, after.Nodes.Count);
        Assert.Equal(map.Edges.Count, after.Edges.Count);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync("/api/v1/control-plane/registry/map/event/placed/versions/1?ownerTeam=team")).StatusCode);
        await registry.AssignContractOwner(ContractArtifactType.Event, "placed", "1", context.Id, service.Id);
        var eventMap = await client.GetFromJsonAsync<BackendMapGraph>("/api/v1/control-plane/registry/map/event/placed/versions/1?ownerTeam=team");
        Assert.NotNull(eventMap);
        Assert.Equal(eventDefinition.Id, eventMap.Root.ContractDefinitionId);
        var flows = scope.ServiceProvider.GetRequiredService<IContractFlowRegistryRepository>();
        await flows.AddOrchestrationConsumer(ContractArtifactType.Event, "placed", "1", "workflow", "1");
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync(serviceUrl)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync("/api/v1/control-plane/registry/map/orchestration/workflow/versions/1?ownerTeam=team")).StatusCode);
        const string orchestrationPath = "/api/v1/control-plane/registry/map/orchestrations";
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(orchestrationPath, new RegisterBackendMapOrchestrationRequest("workflow", "1", ""))).StatusCode);
        var created = await client.PostAsJsonAsync(orchestrationPath, new RegisterBackendMapOrchestrationRequest("workflow", "1", "workflow-team"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var registered = await created.Content.ReadFromJsonAsync<BackendMapNode>();
        Assert.NotNull(registered);
        Assert.NotEqual(Guid.Empty, registered.Id.Id);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(orchestrationPath, new RegisterBackendMapOrchestrationRequest("workflow", "1", "different-owner"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/v1/control-plane/registry/map/orchestration/workflow/versions/1?ownerTeam=different-owner")).StatusCode);
        var orchestrationMap = await client.GetFromJsonAsync<BackendMapGraph>("/api/v1/control-plane/registry/map/orchestration/workflow/versions/1?ownerTeam=workflow-team");
        Assert.NotNull(orchestrationMap);
        Assert.Equal(registered.Id, orchestrationMap.Root.Id);
        Assert.Contains(orchestrationMap.Edges, edge => edge.From == registered.Id && edge.Relation == BackendMapRelationKind.Consumes);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(serviceUrl)).StatusCode);
        var secondContext = await registry.RegisterBoundedContext("other", "1", "domain", RegistryLifecycle.Active);
        await registry.RegisterService(secondContext.Id, "orders", "1", "team", RegistryLifecycle.Active, [env.Id]);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync(serviceUrl)).StatusCode);
    }

    [Fact]
    public async Task GraphApiRequiresExplicitOwnershipAndPreservesErrorSemantics()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddKnOwlFixtureAuthorization();
        builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        var graph = new TestGraph();
        builder.Services.AddSingleton<IBackendMapGraph>(graph);
        await using var app = builder.Build();
        app.MapKnOwlControlPlaneApi();
        await app.StartAsync();
        using var client = app.GetTestClient();
        const string root = "/api/v1/control-plane/registry/map/service/orders/versions/1";

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(root)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(root + "?ownerTeam=%20team")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(root.Replace("/service/", "/unknown/") + "?ownerTeam=team")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(root + "?ownerTeam=missing")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.GetAsync(root + "?ownerTeam=ambiguous")).StatusCode);
        var result = await client.GetFromJsonAsync<BackendMapGraph>(root + "?ownerTeam=team");
        Assert.NotNull(result);
        Assert.Equal("team", result.Root.OwnerTeam);
        Assert.Equal(new BackendMapQuery(BackendMapNodeKind.Service, "orders", "1", "team"), graph.LastQuery);
    }

    private sealed class TestGraph : IBackendMapGraph
    {
        public BackendMapQuery? LastQuery { get; private set; }
        public Task<BackendMapGraph?> Query(BackendMapQuery query, CancellationToken cancellationToken = default)
        {
            LastQuery = query;
            if (query.OwnerTeam == "ambiguous") throw new InvalidOperationException("Ambiguous version.");
            if (query.OwnerTeam == "missing") return Task.FromResult<BackendMapGraph?>(null);
            var root = new BackendMapNode(new(BackendMapNodeKind.Service, Guid.NewGuid()), query.Key, query.VersionNumber, query.OwnerTeam);
            return Task.FromResult<BackendMapGraph?>(new(root, [root], []));
        }
    }
}
