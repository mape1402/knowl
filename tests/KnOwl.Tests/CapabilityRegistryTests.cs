using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

public sealed class CapabilityRegistryTests
{
    [Fact]
    public async Task ExactVersionReturnsEveryDeclaredProviderAndExposesOrphanAndAmbiguity()
    {
        var name = Guid.NewGuid().ToString();
        using var provider = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(name)).BuildServiceProvider();
        Guid capabilityId;
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var environment = new RuntimeEnvironment { Code = "test", Name = "Test" };
            db.Add(environment); await db.SaveChangesAsync();
            var services = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await services.RegisterBoundedContext("stock", "1.0.0", "ops", RegistryLifecycle.Active);
            var one = await services.RegisterService(context.Id, "alpha", "1.0.0", "team-a", RegistryLifecycle.Active, [environment.Id]);
            var two = await services.RegisterService(context.Id, "beta", "2.0.0", "team-b", RegistryLifecycle.Active, [environment.Id]);
            var registry = scope.ServiceProvider.GetRequiredService<ICapabilityRegistryRepository>();
            var orphan = await registry.RegisterCapability("reserve", "1.0.0", "product", "stable");
            Assert.True(orphan.IsOrphan); Assert.False(orphan.HasMultipleProviders);
            capabilityId = orphan.Id;
            await registry.AddProvider(capabilityId, two.Id);
            await registry.AddProvider(capabilityId, one.Id);
            await Assert.ThrowsAsync<InvalidOperationException>(() => registry.AddProvider(capabilityId, one.Id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => registry.AddProvider(capabilityId, Guid.NewGuid()));
            await Assert.ThrowsAsync<InvalidOperationException>(() => registry.AddProvider(Guid.NewGuid(), one.Id));
            await Assert.ThrowsAsync<InvalidOperationException>(() => registry.RegisterCapability("reserve", "1.0.0", "other", "stable"));
        }
        using var read = provider.CreateScope();
        var reader = read.ServiceProvider.GetRequiredService<ICapabilityRegistry>();
        var result = await reader.GetCapability("reserve", "1.0.0");
        Assert.NotNull(result); Assert.Equal(capabilityId, result.Id);
        Assert.Equal("product", result.OwnerTeam); Assert.Equal("stable", result.Maturity);
        Assert.False(result.IsOrphan); Assert.True(result.HasMultipleProviders);
        Assert.Equal(["alpha", "beta"], result.Providers.Select(x => x.Key));
        Assert.Equal(["team-a", "team-b"], result.Providers.Select(x => x.OwnerTeam));
        Assert.Null(await reader.GetCapability("reserve", "2.0.0"));
    }

    [Theory]
    [InlineData("", "1.0", "team", "stable")]
    [InlineData("reserve", "", "team", "stable")]
    [InlineData("reserve", "1.0", "", "stable")]
    [InlineData("reserve", "1.0", "team", "")]
    public async Task CapabilityRequiresExplicitVersionOwnerAndMaturity(string key, string version, string owner, string maturity)
    {
        var name = Guid.NewGuid().ToString();
        using var provider = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(name)).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var registry = scope.ServiceProvider.GetRequiredService<ICapabilityRegistryRepository>();
        await Assert.ThrowsAnyAsync<ArgumentException>(() => registry.RegisterCapability(key, version, owner, maturity));
    }
}
