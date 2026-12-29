using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

public sealed class ContractFlowRegistryTests
{
    [Theory]
    [InlineData(ContractArtifactType.Event)]
    [InlineData(ContractArtifactType.Command)]
    public async Task ExplicitParticipantsAndOrphansAreSpecificToContractVersion(ContractArtifactType type)
    {
        using var provider = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString())).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var env = new RuntimeEnvironment { Code = "test", Name = "Test" };
        db.Add(env);
        if (type == ContractArtifactType.Event)
            db.Events.Add(new EventDefinition { Key = "updated", Versions = [new EventVersion { VersionNumber = "1" }, new EventVersion { VersionNumber = "2" }] });
        else
            db.Commands.Add(new CommandDefinition { Key = "updated", Versions = [new CommandVersion { VersionNumber = "1" }, new CommandVersion { VersionNumber = "2" }] });
        await db.SaveChangesAsync();
        var owners = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
        var context = await owners.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
        var producer = await owners.RegisterService(context.Id, "producer", "1", "team-a", RegistryLifecycle.Active, [env.Id]);
        var consumer = await owners.RegisterService(context.Id, "consumer", "2", "team-b", RegistryLifecycle.Active, [env.Id]);
        await owners.AssignContractOwner(type, "updated", "1", context.Id, producer.Id);
        var registry = scope.ServiceProvider.GetRequiredService<IContractFlowRegistryRepository>();
        var orphan = await registry.GetContractFlow(type, "updated", "1");
        Assert.NotNull(orphan); Assert.True(orphan.IsOrphan); Assert.Equal("team-a", orphan.Owner?.OwnerTeam);
        await registry.SetProducer(type, "updated", "1", producer.Id);
        await registry.AddServiceConsumer(type, "updated", "1", consumer.Id);
        await registry.AddOrchestrationConsumer(type, "updated", "1", "reserve-stock", "3");
        var flow = await registry.GetContractFlow(type, "updated", "1");
        Assert.NotNull(flow); Assert.False(flow.IsOrphan); Assert.Equal(producer.Id, flow.Producer?.Id);
        Assert.Equal(consumer.Id, Assert.Single(flow.ConsumingServices).Id);
        Assert.Equal(new OrchestrationConsumer("reserve-stock", "3"), Assert.Single(flow.ConsumingOrchestrations));
        Assert.True((await registry.GetContractFlow(type, "updated", "2"))!.IsOrphan);
        Assert.Null(await registry.GetContractFlow(type, "updated", "missing"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.SetProducer(type, "updated", "1", consumer.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.AddServiceConsumer(type, "updated", "1", consumer.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.AddOrchestrationConsumer(type, "updated", "1", "reserve-stock", "3"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.AddServiceConsumer(type, "updated", "1", Guid.NewGuid()));
        await Assert.ThrowsAsync<ArgumentException>(() => registry.AddOrchestrationConsumer(type, "updated", "1", "reserve-stock", ""));
    }

    [Fact]
    public async Task AmbiguousContractIdentityIsNeverGuessed()
    {
        using var provider = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString())).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        db.Events.AddRange(new EventDefinition { Key = "same", Versions = [new EventVersion { VersionNumber = "1" }] }, new EventDefinition { Key = "same", Versions = [new EventVersion { VersionNumber = "1" }] });
        await db.SaveChangesAsync();
        var registry = scope.ServiceProvider.GetRequiredService<IContractFlowRegistryRepository>();
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.GetContractFlow(ContractArtifactType.Event, "same", "1"));
    }
}
