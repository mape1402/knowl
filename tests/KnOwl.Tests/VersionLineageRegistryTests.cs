using System.Net;
using System.Net.Http.Json;
using KnOwl.Contracts.Registry;
using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

public sealed class VersionLineageRegistryTests
{
    [Fact]
    public async Task RegistryResolvesExplicitServiceApiConsumerAndContractOwners()
    {
        var database = Guid.NewGuid().ToString();
        using var provider = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(database)).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var env = new RuntimeEnvironment { Code = "test", Name = "Test" };
        var eventVersion = new EventVersion { VersionNumber = "1" };
        db.Add(env); db.Events.Add(new EventDefinition { Key = "changed", Versions = [eventVersion] }); await db.SaveChangesAsync();
        var owners = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
        var context = await owners.RegisterBoundedContext("stock", "1", "operations", RegistryLifecycle.Active);
        var service = await owners.RegisterService(context.Id, "worker", "1", "worker-team", RegistryLifecycle.Active, [env.Id]);
        await owners.AssignContractOwner(ContractArtifactType.Event, "changed", "1", context.Id, service.Id);
        var operations = scope.ServiceProvider.GetRequiredService<IApiOperationRegistryRepository>();
        var api = await operations.RegisterOperation(new(Guid.Empty, service.Id, "get", "1", "http", "GET", "/", null, new("event", "changed", "1"), null, []));
        var messaging = scope.ServiceProvider.GetRequiredService<IMessagingInventoryRegistryRepository>();
        var consumer = await messaging.RegisterMessaging(new(Guid.Empty, service.Id, "listen", "1", "consumer", "topic", "events", ContractArtifactType.Event, "changed", "1", "at-least-once"));
        var flow = scope.ServiceProvider.GetRequiredService<IContractFlowRegistryRepository>();
        await flow.AddServiceConsumer(ContractArtifactType.Event, "changed", "1", service.Id);
        await flow.AddOrchestrationConsumer(ContractArtifactType.Event, "changed", "1", "reserve", "2");
        var registry = scope.ServiceProvider.GetRequiredService<IVersionLineageRegistryRepository>();
        var impact = await registry.GetImpact(new("event", eventVersion.Id));
        Assert.Equal("worker-team", impact.Target.OwnerTeam);
        Assert.Equal(new[] { api.Id, consumer.Id, service.Id }, impact.Dependents.Select(x => x.Id));
        Assert.All(impact.Dependents, x => Assert.Equal("worker-team", x.OwnerTeam));
        Assert.Equal(new OrchestrationConsumer("reserve", "2"), Assert.Single(impact.UnresolvedOrchestrations));
        Assert.True(impact.KnownRelationshipsOnly);
    }

    [Fact]
    public async Task LineageAndImpactUseExplicitInventoryVersionsAcrossRequests()
    {
        var builder = WebApplication.CreateBuilder();         builder.Services.AddKnOwlFixtureAuthorization();
builder.WebHost.UseTestServer();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(database));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi(); await app.StartAsync();
        Guid first, second, dependent;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var env = new RuntimeEnvironment { Code = "test", Name = "Test" }; db.Add(env); await db.SaveChangesAsync();
            var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await registry.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
            first = (await registry.RegisterService(context.Id, "stock", "1", "ops", RegistryLifecycle.Active, [env.Id])).Id;
            second = (await registry.RegisterService(context.Id, "stock", "2", "ops", RegistryLifecycle.Active, [env.Id])).Id;
            dependent = (await registry.RegisterService(context.Id, "orders", "1", "sales", RegistryLifecycle.Active, [env.Id])).Id;
        }
        using var client = app.GetTestClient();
        const string root = "/api/v1/control-plane/registry";
        var firstRef = new InventoryVersionId("service", first);
        var secondRef = new InventoryVersionId("service", second);
        var dependentRef = new InventoryVersionId("service", dependent);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync($"{root}/lineage/service/{first}/deprecate", new DeprecateVersionRequest(secondRef))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{root}/lineage/service/{first}/deprecate", new DeprecateVersionRequest(secondRef))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"{root}/lineage/service/{second}/deprecate", new DeprecateVersionRequest(firstRef))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync(root + "/dependencies", new RegisterVersionDependencyRequest(dependentRef, firstRef))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(root + "/dependencies", new RegisterVersionDependencyRequest(dependentRef, firstRef))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(root + "/dependencies", new RegisterVersionDependencyRequest(new("service", Guid.NewGuid()), firstRef))).StatusCode);
        var lineage = await client.GetFromJsonAsync<VersionLineage>($"{root}/lineage/service/{first}");
        Assert.NotNull(lineage); Assert.Equal(second, Assert.Single(lineage.Deprecations).Replacement?.Id);
        var impact = await client.GetFromJsonAsync<VersionImpact>($"{root}/impact/service/{first}");
        Assert.NotNull(impact); Assert.Equal(dependent, Assert.Single(impact.Dependents).Id);
        Assert.Equal("sales", impact.Dependents[0].OwnerTeam);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"{root}/impact/unknown/{first}")).StatusCode);
    }
}
