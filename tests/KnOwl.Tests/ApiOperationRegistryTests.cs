using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

public sealed class ApiOperationRegistryTests
{
    [Fact]
    public async Task ManualHttpAndGrpcOperationsPreserveExplicitIdentityAndContracts()
    {
        var database = Guid.NewGuid().ToString();
        using var provider = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(database)).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var environment = new RuntimeEnvironment { Code = "test", Name = "Test" };
        db.Add(environment); await db.SaveChangesAsync();
        var parents = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
        var context = await parents.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
        var service = await parents.RegisterService(context.Id, "inventory", "1", "ops", RegistryLifecycle.Active, [environment.Id]);
        var registry = scope.ServiceProvider.GetRequiredService<IApiOperationRegistryRepository>();
        var request = new ApiOperationContract("command", "reserve", "1");
        var response = new ApiOperationContract("event", "reserved", "2");
        var http = new ApiOperationRegistration(Guid.Empty, service.Id, "reserve", "1", "http", "POST", "/reserve", null, request, response, ["oauth2"]);
        await registry.RegisterOperation(http);
        var grpc = new ApiOperationRegistration(Guid.Empty, service.Id, "lookup", "2", "grpc", null, null, "Inventory/Lookup", null, response, []);
        await registry.RegisterOperation(grpc);
        var read = await registry.GetOperation(service.Id, "reserve", "1");
        Assert.NotNull(read); Assert.Equal(request, read.RequestContract); Assert.Equal(response, read.ResponseContract);
        Assert.Equal(["oauth2"], read.AuthenticationRequirements); Assert.Equal("/reserve", read.HttpPath);
        Assert.Equal("Inventory/Lookup", (await registry.GetOperation(service.Id, "lookup", "2"))?.Rpc);
        Assert.Null(await registry.GetOperation(service.Id, "reserve", "2"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.RegisterOperation(http));
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.RegisterOperation(http with { ServiceId = Guid.NewGuid() }));
        await Assert.ThrowsAsync<ArgumentException>(() => registry.RegisterOperation(http with { VersionNumber = "" }));
        await Assert.ThrowsAsync<ArgumentException>(() => registry.RegisterOperation(http with { Rpc = "Inventory/Lookup" }));
        await Assert.ThrowsAsync<ArgumentException>(() => registry.RegisterOperation(grpc with { Rpc = "" }));
    }
}
