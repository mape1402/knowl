using System.Net;
using System.Net.Http.Json;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Authorization;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

public sealed class RegistryApiTests
{
    [Fact]
    public async Task ExactVersionEndpointsExposeExplicitOwnersAndRejectMissingOrAmbiguousContracts()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var databaseName = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(options => options.UseInMemoryDatabase(databaseName));
        await using var app = builder.Build();
        app.MapKnOwlControlPlaneApi();
        await app.StartAsync();
        BoundedContextRegistration context;
        ServiceRegistration service;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var environment = new RuntimeEnvironment { Code = "test", Name = "Test" };
            db.Add(environment);
            db.Events.Add(new EventDefinition { Key = "stock-adjusted", Versions = [new EventVersion { VersionNumber = "1.0.0" }] });
            await db.SaveChangesAsync();
            var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            context = await registry.RegisterBoundedContext("stock", "1.0.0", "operations", RegistryLifecycle.Active);
            service = await registry.RegisterService(context.Id, "ledger", "1.0.0", "inventory", RegistryLifecycle.Active, [environment.Id]);
            await registry.AssignContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0", context.Id, service.Id);
        }

        using var http = app.GetTestClient();
        var contextReply = await http.GetFromJsonAsync<BoundedContextRegistration>("/api/v1/control-plane/registry/contexts/stock/versions/1.0.0");
        Assert.Equal("operations", contextReply?.OwnerTeam);
        var serviceReply = await http.GetFromJsonAsync<ServiceRegistration>($"/api/v1/control-plane/registry/contexts/{context.Id}/services/ledger/versions/1.0.0");
        Assert.Equal(service.Id, serviceReply?.Id);
        var owner = await http.GetFromJsonAsync<ContractOwnership>("/api/v1/control-plane/registry/contracts/event/stock-adjusted/versions/1.0.0/owner");
        Assert.Equal("inventory", owner?.OwnerTeam);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/v1/control-plane/registry/contexts/stock/versions/2.0.0")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"/api/v1/control-plane/registry/contexts/{Guid.NewGuid()}/services/ledger/versions/1.0.0")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/v1/control-plane/registry/contracts/event/missing/versions/1.0.0/owner")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/v1/control-plane/registry/contracts/invalid/stock-adjusted/versions/1.0.0/owner")).StatusCode);

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            db.Events.Add(new EventDefinition { Key = "stock-adjusted", Versions = [new EventVersion { VersionNumber = "1.0.0" }] });
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Conflict, (await http.GetAsync("/api/v1/control-plane/registry/contracts/event/stock-adjusted/versions/1.0.0/owner")).StatusCode);
    }

    [Fact]
    public async Task RegistryRoutesUseConfiguredReadPolicy()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(options => options.UseInMemoryDatabase("registry-policy"));
        await using var app = builder.Build();
        app.MapKnOwlControlPlaneApi(new KnOwlApiAuthorizationOptions { RegistryReadPolicy = "registry-read" });
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().Where(endpoint => endpoint.RoutePattern.RawText!.Contains("/registry/"));
        Assert.Equal(3, endpoints.Count());
        Assert.All(endpoints, endpoint => Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), data => data.Policy == "registry-read"));
    }
}
