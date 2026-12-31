using System.Net;
using System.Net.Http.Json;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Api.Contracts;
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

public sealed class ApiOperationRegistryApiTests
{
    [Fact]
    public async Task ManualAndOpenApiOperationsExposeExactOwnerAndVersion()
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
            var env = new RuntimeEnvironment { Code = "test", Name = "Test" }; db.Add(env); await db.SaveChangesAsync();
            var parents = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await parents.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
            serviceId = (await parents.RegisterService(context.Id, "inventory", "1", "ops", RegistryLifecycle.Active, [env.Id])).Id;
        }
        using var client = app.GetTestClient();
        var root = $"/api/v1/control-plane/registry/services/{serviceId}/operations";
        var request = new RegisterApiOperationRequest("lookup", "1", "grpc", null, null, "Inventory/Lookup", null, null, []);
        var created = await client.PostAsJsonAsync(root, request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(root, request)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync(root, request with { VersionNumber = "" })).StatusCode);
        const string document = """{"openapi":"3.0.3","info":{"version":"2"},"paths":{"/health":{"get":{"operationId":"health","responses":{"204":{"description":"ok"}}}}}}""";
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync(root + "/import-openapi", new ImportOpenApiRequest(document, new Dictionary<string, ApiOperationContract>()))).StatusCode);
        var operations = await client.GetFromJsonAsync<ApiOperationRegistration[]>(root);
        Assert.NotNull(operations); Assert.Equal(["health", "lookup"], operations.Select(x => x.Key));
        var health = await client.GetFromJsonAsync<ApiOperationRegistration>(root + "/health/versions/2");
        Assert.NotNull(health); Assert.Equal(serviceId, health.ServiceId); Assert.Equal("GET", health.HttpMethod);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/v1/control-plane/registry/services/{Guid.NewGuid()}/operations")).StatusCode);
    }
}
