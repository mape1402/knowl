using System.Net;
using System.Net.Http.Json;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Authorization;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Api.Contracts;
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
    public async Task RegistrationEndpointsRejectMissingOwnersOrOrphansAndExposeTheDeclaredOwner()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddKnOwlFixtureAuthorization();
        builder.WebHost.UseTestServer();
        var databaseName = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(options => options.UseInMemoryDatabase(databaseName));
        await using var app = builder.Build();
        app.MapKnOwlControlPlaneApi();
        await app.StartAsync();
        var environment = new RuntimeEnvironment { Code = "test", Name = "Test" };
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            db.Add(environment);
            db.Events.Add(new EventDefinition { Key = "stock-adjusted", Versions = [new EventVersion { VersionNumber = "1.0.0" }] });
            await db.SaveChangesAsync();
        }
        using var http = app.GetTestClient();
        const string basePath = "/api/v1/control-plane/registry";
        var invalid = await http.PostAsJsonAsync(basePath + "/contexts", new RegisterContextRequest("stock", "1.0.0", "", RegistryLifecycle.Active));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var request = new RegisterContextRequest("stock", "1.0.0", "operations", RegistryLifecycle.Active);
        var created = await http.PostAsJsonAsync(basePath + "/contexts", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var context = await created.Content.ReadFromJsonAsync<BoundedContextRegistration>();
        Assert.NotNull(context);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(basePath + "/contexts", request)).StatusCode);
        var serviceRequest = new RegisterServiceRequest("ledger", "1.0.0", "inventory", RegistryLifecycle.Active, [environment.Id]);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync($"{basePath}/contexts/{Guid.NewGuid()}/services", serviceRequest)).StatusCode);
        var serviceResponse = await http.PostAsJsonAsync($"{basePath}/contexts/{context.Id}/services", serviceRequest);
        Assert.Equal(HttpStatusCode.Created, serviceResponse.StatusCode);
        var service = await serviceResponse.Content.ReadFromJsonAsync<ServiceRegistration>();
        Assert.NotNull(service);
        var path = basePath + "/contracts/event/stock-adjusted/versions/1.0.0/owner";
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(path, new AssignContractOwnerRequest(context.Id, Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync(path, new AssignContractOwnerRequest(context.Id, service.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(path, new AssignContractOwnerRequest(context.Id, service.Id))).StatusCode);
        var owner = await http.GetFromJsonAsync<ContractOwnership>(path);
        Assert.Equal("inventory", owner?.OwnerTeam);
    }

    [Fact]
    public async Task ExactVersionEndpointsExposeExplicitOwnersAndRejectMissingOrAmbiguousContracts()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddKnOwlFixtureAuthorization();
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
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/v1/control-plane/registry/contexts/%20stock/versions/1.0.0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/v1/control-plane/registry/contexts/stock/versions/1.0.0%20")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync($"/api/v1/control-plane/registry/contexts/{context.Id}/services/%20ledger/versions/1.0.0")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync($"/api/v1/control-plane/registry/contexts/{context.Id}/services/ledger/versions/1.0.0%20")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/v1/control-plane/registry/contracts/event/%20stock-adjusted/versions/1.0.0/owner")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.GetAsync("/api/v1/control-plane/registry/contracts/event/stock-adjusted/versions/1.0.0%20/owner")).StatusCode);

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
        builder.Services.AddKnOwlFixtureAuthorization();
        builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(options => options.UseInMemoryDatabase("registry-policy"));
        await using var app = builder.Build();
        app.MapKnOwlControlPlaneApi(new KnOwlApiAuthorizationOptions { RegistryReadPolicy = "registry-read", RegistryWritePolicy = "registry-write", DocumentationReadPolicy = "docs-read" });
        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().Where(endpoint => endpoint.RoutePattern.RawText!.Contains("/registry/"));
        Assert.Equal(29, endpoints.Count());
        Assert.Single(endpoints, endpoint => endpoint.RoutePattern.RawText!.EndsWith("/map/reconcile", StringComparison.Ordinal));
        var documentation = Assert.Single(endpoints, endpoint => endpoint.RoutePattern.RawText!.EndsWith("/map/documentation", StringComparison.Ordinal));
        Assert.Contains(documentation.Metadata.GetOrderedMetadata<IAuthorizeData>(), data => data.Policy == "docs-read");
        Assert.All(endpoints, endpoint =>
        {
            var method = endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.IHttpMethodMetadata>()!.HttpMethods.Single();
            var readOnly = method == "GET" || (method == "POST" && endpoint.RoutePattern.RawText!.EndsWith("/map/reconcile", StringComparison.Ordinal));
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), data => data.Policy == (readOnly ? "registry-read" : "registry-write"));
        });
    }
}
