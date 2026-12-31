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

public sealed class CapabilityRegistryApiTests
{
    [Fact]
    public async Task ConsumerCanRegisterAndReadEveryProviderWithoutGuessing()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddKnOwlFixtureAuthorization();
        builder.WebHost.UseTestServer();
        var name = Guid.NewGuid().ToString();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(name));
        await using var app = builder.Build();
        app.MapKnOwlControlPlaneApi();
        await app.StartAsync();
        ServiceRegistration first, second;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var environment = new RuntimeEnvironment { Code = "test", Name = "Test" };
            db.Add(environment); await db.SaveChangesAsync();
            var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await registry.RegisterBoundedContext("stock", "1.0.0", "ops", RegistryLifecycle.Active);
            first = await registry.RegisterService(context.Id, "alpha", "1.0.0", "team-a", RegistryLifecycle.Active, [environment.Id]);
            second = await registry.RegisterService(context.Id, "beta", "1.0.0", "team-b", RegistryLifecycle.Active, [environment.Id]);
        }
        using var http = app.GetTestClient();
        const string root = "/api/v1/control-plane/registry/capabilities";
        var invalid = await http.PostAsJsonAsync(root, new RegisterCapabilityRequest("reserve", "", "team", "stable"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var request = new RegisterCapabilityRequest("reserve", "1.0.0", "product", "stable");
        var created = await http.PostAsJsonAsync(root, request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var capability = await created.Content.ReadFromJsonAsync<CapabilityRegistration>();
        Assert.NotNull(capability); Assert.True(capability.IsOrphan);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(root, request)).StatusCode);
        var providers = $"{root}/{capability.Id}/providers";
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(providers, new AddCapabilityProviderRequest(Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync(providers, new AddCapabilityProviderRequest(first.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(providers, new AddCapabilityProviderRequest(first.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await http.PostAsJsonAsync(providers, new AddCapabilityProviderRequest(second.Id))).StatusCode);
        var result = await http.GetFromJsonAsync<CapabilityRegistration>($"{root}/reserve/versions/1.0.0");
        Assert.NotNull(result); Assert.True(result.HasMultipleProviders); Assert.False(result.IsOrphan);
        Assert.Equal(["alpha", "beta"], result.Providers.Select(x => x.Key));
        Assert.Equal(["team-a", "team-b"], result.Providers.Select(x => x.OwnerTeam));
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync($"{root}/reserve/versions/2.0.0")).StatusCode);
    }
}
