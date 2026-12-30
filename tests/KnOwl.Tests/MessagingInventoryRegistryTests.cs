using System.Net;
using System.Net.Http.Json;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;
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

public sealed class MessagingInventoryRegistryTests
{
    [Fact]
    public async Task MessagingInventoryExposesExactServiceContractChannelAndDelivery()
    {
        var builder = WebApplication.CreateBuilder();         builder.Services.AddKnOwlFixtureAuthorization();
builder.WebHost.UseTestServer();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(database));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi(); await app.StartAsync();
        Guid serviceId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var env = new RuntimeEnvironment { Code = "test", Name = "Test" };
            db.Add(env);
            db.Events.Add(new EventDefinition { Key = "stock-adjusted", Versions = [new EventVersion { VersionNumber = "1" }] });
            db.Commands.Add(new CommandDefinition { Key = "reserve", Versions = [new CommandVersion { VersionNumber = "2" }] });
            await db.SaveChangesAsync();
            var parents = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await parents.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
            serviceId = (await parents.RegisterService(context.Id, "inventory", "1", "ops", RegistryLifecycle.Active, [env.Id])).Id;
        }
        using var client = app.GetTestClient();
        var root = $"/api/v1/control-plane/registry/services/{serviceId}/messaging";
        var producer = new RegisterMessagingRequest("updates", "1", "producer", "topic", "stock.events", "event", "stock-adjusted", "1", "at-least-once");
        var consumer = new RegisterMessagingRequest("reserve", "2", "consumer", "queue", "stock.commands", "command", "reserve", "2", "at-most-once");
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(root, producer)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(root, consumer)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(root, producer)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(root, producer with { Key = "missing", ContractVersion = "9" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(root, producer with { Role = "unknown" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(root, producer with { DeliverySemantics = "" })).StatusCode);
        var entries = await client.GetFromJsonAsync<MessagingRegistration[]>(root);
        Assert.NotNull(entries); Assert.Equal(["reserve", "updates"], entries.Select(x => x.Key));
        var result = await client.GetFromJsonAsync<MessagingRegistration>(root + "/updates/versions/1");
        Assert.NotNull(result); Assert.Equal(serviceId, result.ServiceId); Assert.Equal(ContractArtifactType.Event, result.ContractType);
        Assert.Equal("stock.events", result.ChannelName); Assert.Equal("at-least-once", result.DeliverySemantics);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(root + "/updates/versions/2")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/control-plane/registry/services/{Guid.NewGuid()}/messaging")).StatusCode);
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            db.Events.Add(new EventDefinition { Key = "stock-adjusted", Versions = [new EventVersion { VersionNumber = "1" }] });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(root, producer with { Key = "ambiguous" })).StatusCode);
    }
}
