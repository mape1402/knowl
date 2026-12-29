using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;

namespace KnOwl.Tests;

public sealed class VersionLineageCalculatorTests
{
    [Fact]
    public void LineageFollowsExplicitReplacementsAndRetainsTerminalDeprecation()
    {
        var first = Item("service", "stock", "1");
        var second = Item("service", "stock", "2");
        var result = VersionLineageCalculator.Lineage(first, [new(first, second), new(second, null)]);
        Assert.Equal(new[] { first.Id, second.Id }, result.Deprecations.Select(x => x.Version.Id));
        Assert.Null(result.Deprecations[1].Replacement);
    }

    [Fact]
    public void LineageRejectsAmbiguousCyclesAndDifferentKinds()
    {
        var first = Item("service", "stock", "1");
        var second = Item("service", "stock", "2");
        Assert.Throws<InvalidOperationException>(() => VersionLineageCalculator.Lineage(first, [new(first, second), new(first, null)]));
        Assert.Throws<InvalidOperationException>(() => VersionLineageCalculator.Lineage(first, [new(first, second), new(second, first)]));
        Assert.Throws<ArgumentException>(() => VersionLineageCalculator.Lineage(first, [new(first, Item("api", "stock", "2"))]));
    }

    [Fact]
    public void ImpactReturnsTransitiveDeclaredDependentsOnceEvenWithCycle()
    {
        var contract = Item("contract", "event", "1");
        var consumer = Item("consumer", "worker", "2");
        var service = Item("service", "inventory", "3");
        var impact = VersionLineageCalculator.Impact(contract,
            [new(consumer, contract), new(service, consumer), new(contract, service), new(consumer, contract)]);
        Assert.Equal(new[] { consumer.Id, service.Id }, impact.Dependents.Select(x => x.Id));
        Assert.Empty(VersionLineageCalculator.Impact(contract, []).Dependents);
    }

    [Fact]
    public void ImpactRejectsMissingOwnershipAndConflictingVersionIdentity()
    {
        var contract = Item("contract", "event", "1");
        Assert.Throws<ArgumentException>(() => VersionLineageCalculator.Impact(contract with { OwnerTeam = "" }, []));
        Assert.Throws<InvalidOperationException>(() => VersionLineageCalculator.Impact(contract,
            [new(Item("consumer", "worker", "1"), contract with { VersionNumber = "2" })]));
    }

    private static InventoryVersion Item(string kind, string key, string version)
        => new(kind, Guid.NewGuid(), key, version, "team");
}
