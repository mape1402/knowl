using System.Net;
using System.Net.Http.Json;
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

public sealed class ContractFlowRegistryApiTests
{
    [Fact]
    public async Task ExactContractFlowIsReadableAndAcceptsOnlyExplicitParticipants()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddKnOwlFixtureAuthorization();
        builder.WebHost.UseTestServer();
        var database = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(database));
        await using var app = builder.Build();
        app.MapKnOwlControlPlaneApi();
        await app.StartAsync();
        Guid serviceId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var env = new RuntimeEnvironment { Code = "test", Name = "Test" };
            db.Add(env);
            db.Events.Add(new EventDefinition { Key = "updated", Versions = [new EventVersion { VersionNumber = "1" }] });
            await db.SaveChangesAsync();
            var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await registry.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
            serviceId = (await registry.RegisterService(context.Id, "producer", "1", "ops", RegistryLifecycle.Active, [env.Id])).Id;
        }
        using var http = app.GetTestClient();
        const string root = "/api/v1/control-plane/registry/contracts/event/updated/versions/1";
        Assert.True((await http.GetFromJsonAsync<ContractFlow>($"{root}/flow"))!.IsOrphan);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync($"{root}/producer", new ContractFlowServiceRequest(Guid.Empty))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync($"{root}/producer", new ContractFlowServiceRequest(Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync($"{root}/producer", new ContractFlowServiceRequest(serviceId))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync($"{root}/producer", new ContractFlowServiceRequest(serviceId))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync($"{root}/consumer-orchestrations", new ContractFlowOrchestrationRequest("reserve", "2"))).StatusCode);
        var flow = await http.GetFromJsonAsync<ContractFlow>($"{root}/flow");
        Assert.NotNull(flow); Assert.False(flow.IsOrphan); Assert.Equal(serviceId, flow.Producer?.Id);
        Assert.Equal(new OrchestrationConsumer("reserve", "2"), Assert.Single(flow.ConsumingOrchestrations));
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/v1/control-plane/registry/contracts/event/updated/versions/2/flow")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/v1/control-plane/registry/contracts/unknown/updated/versions/1/flow")).StatusCode);
    }
}
