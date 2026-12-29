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

public sealed class BoundedContextRegistryTests
{
    [Fact]
    public void SqlServerSampleMigrationMatchesTheControlPlaneModel()
    {
        var options = new DbContextOptionsBuilder<KnOwlDbContext>()
            .UseSqlServer("Server=localhost;Database=KnOwlRegistryModel;Integrated Security=true",
                sql => sql.MigrationsAssembly("KnOwl.ControlPlaneHost.Sample")).Options;
        using var db = new KnOwlDbContext(options);

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task ExactVersionsAndExplicitOwnersSurviveAcrossScopes()
    {
        using var provider = CreateProvider();
        BoundedContextRegistration context;
        ServiceRegistration service;
        var production = new RuntimeEnvironment { Code = "production", Name = "Production" };
        var staging = new RuntimeEnvironment { Code = "staging", Name = "Staging" };
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            db.AddRange(production, staging);
            db.Events.Add(NewEvent("stock-adjusted", "1.0.0", "2.0.0", ""));
            db.Commands.Add(new CommandDefinition
            {
                Key = "stock-adjusted",
                Versions = [new CommandVersion { VersionNumber = "1.0.0" }]
            });
            await db.SaveChangesAsync();

            var repository = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            context = await repository.RegisterBoundedContext("stock", "1.0.0", "operations", RegistryLifecycle.Active);
            service = await repository.RegisterService(context.Id, "ledger", "1.0.0", "inventory", RegistryLifecycle.Active,
                [production.Id, staging.Id]);
            await repository.RegisterService(context.Id, "ledger", "2.0.0", "inventory-next", RegistryLifecycle.Planned, [staging.Id]);
            await repository.AssignContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0", context.Id, service.Id);
            await repository.AssignContractOwner(ContractArtifactType.Command, "stock-adjusted", "1.0.0", context.Id);
        }

        using var readingScope = provider.CreateScope();
        var registry = readingScope.ServiceProvider.GetRequiredService<IBoundedContextRegistry>();
        Assert.Equal(context, await registry.GetBoundedContext("stock", "1.0.0"));
        Assert.Null(await registry.GetBoundedContext("stock", "2.0.0"));

        var owner = Assert.IsType<ContractOwnership>(
            await registry.GetContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0"));
        Assert.Equal(ContractArtifactType.Event, owner.ContractType);
        Assert.Equal("stock-adjusted", owner.ContractKey);
        Assert.Equal("1.0.0", owner.VersionNumber);
        Assert.Equal(context, owner.BoundedContext);
        Assert.Equal(service.Id, owner.Service?.Id);
        Assert.Equal("inventory", owner.OwnerTeam);
        Assert.Equal(new[] { production.Id, staging.Id }.Order(), owner.Service!.EnvironmentIds);
        Assert.Equal("inventory-next", (await registry.GetService(context.Id, "ledger", "2.0.0"))?.OwnerTeam);
        Assert.Null(await registry.GetService(context.Id, "ledger", "3.0.0"));

        var commandOwner = Assert.IsType<ContractOwnership>(
            await registry.GetContractOwner(ContractArtifactType.Command, "stock-adjusted", "1.0.0"));
        Assert.Null(commandOwner.Service);
        Assert.Equal("operations", commandOwner.OwnerTeam);
        Assert.Null(await registry.GetContractOwner(ContractArtifactType.Event, "stock-adjusted", "2.0.0"));
        Assert.Null(await registry.GetContractOwner(ContractArtifactType.Event, "stock-adjusted", "3.0.0"));

        var dbAfter = readingScope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        Assert.Equal(3, await dbAfter.EventVersions.CountAsync());
        Assert.Equal(1, await dbAfter.CommandVersions.CountAsync());
        Assert.Empty(await dbAfter.ContractArtifacts.ToListAsync());
    }

    [Theory]
    [InlineData("", "inventory", RegistryLifecycle.Active)]
    [InlineData(" ", "inventory", RegistryLifecycle.Active)]
    [InlineData("1.0.0", " ", RegistryLifecycle.Active)]
    [InlineData("1.0.0", "inventory", (RegistryLifecycle)0)]
    public async Task RegistrationRequiresVersionOwnerAndLifecycle(
        string versionNumber, string ownerTeam, RegistryLifecycle lifecycle)
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();

        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            repository.RegisterBoundedContext("stock", versionNumber, ownerTeam, lifecycle));
        await Assert.ThrowsAnyAsync<ArgumentException>(() =>
            repository.RegisterService(Guid.NewGuid(), "ledger", versionNumber, ownerTeam, lifecycle, [Guid.NewGuid()]));
    }

    [Fact]
    public async Task RegistryRejectsOrphansDuplicatesAndConflictingOwners()
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var environment = new RuntimeEnvironment { Code = "production", Name = "Production" };
        db.AddRange(environment, NewEvent("stock-adjusted", "1.0.0", ""));
        await db.SaveChangesAsync();

        var repository = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
        var stock = await repository.RegisterBoundedContext("stock", "1.0.0", "operations", RegistryLifecycle.Active);
        var stockV2 = await repository.RegisterBoundedContext("stock", "2.0.0", "operations", RegistryLifecycle.Active);
        var ledger = await repository.RegisterService(stock.Id, "ledger", "1.0.0", "inventory", RegistryLifecycle.Active, [environment.Id]);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.RegisterBoundedContext("stock", "1.0.0", "other-team", RegistryLifecycle.Active));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.RegisterService(stock.Id, "ledger", "1.0.0", "other-team", RegistryLifecycle.Active, [environment.Id]));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.RegisterService(Guid.NewGuid(), "orphan", "1.0.0", "inventory", RegistryLifecycle.Active, [environment.Id]));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.RegisterService(stock.Id, "orphan", "1.0.0", "inventory", RegistryLifecycle.Active, [Guid.NewGuid()]));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.RegisterService(stock.Id, "ambiguous", "1.0.0", "inventory", RegistryLifecycle.Active, [environment.Id, environment.Id]));
        Assert.Null(await repository.GetService(stock.Id, "orphan", "1.0.0"));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.AssignContractOwner(ContractArtifactType.Event, "stock-adjusted", "", stock.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.AssignContractOwner(ContractArtifactType.Event, "stock-adjusted", "2.0.0", stock.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.AssignContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0", Guid.NewGuid()));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.AssignContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0", stockV2.Id, ledger.Id));
        Assert.Null(await repository.GetContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0"));

        await repository.AssignContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0", stock.Id, ledger.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.AssignContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0", stock.Id));
        var owner = await repository.GetContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0");
        Assert.Equal(ledger.Id, owner?.Service?.Id);
    }

    [Fact]
    public async Task DuplicateLegacyContractIdentityFailsEvenWhenOneVersionHasAnOwner()
    {
        using var provider = CreateProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        db.Events.Add(NewEvent("stock-adjusted", "1.0.0"));
        await db.SaveChangesAsync();

        var repository = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
        var context = await repository.RegisterBoundedContext("stock", "1.0.0", "operations", RegistryLifecycle.Active);
        await repository.AssignContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0", context.Id);

        db.Events.Add(NewEvent("stock-adjusted", "1.0.0"));
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.GetContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            repository.AssignContractOwner(ContractArtifactType.Event, "stock-adjusted", "1.0.0", context.Id));
    }

    private static EventDefinition NewEvent(string key, params string[] versions)
        => new() { Key = key, Versions = versions.Select(version => new EventVersion { VersionNumber = version }).ToList() };

    private static ServiceProvider CreateProvider()
    {
        var databaseName = Guid.NewGuid().ToString();
        return new ServiceCollection()
            .AddKnOwlControlPlaneStorageEntityFramework(options => options.UseInMemoryDatabase(databaseName))
            .BuildServiceProvider();
    }
}
