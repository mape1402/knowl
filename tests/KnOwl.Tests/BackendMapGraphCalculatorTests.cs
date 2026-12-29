using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;

namespace KnOwl.Tests;

public sealed class BackendMapGraphCalculatorTests
{
    [Fact]
    public void ReturnsOnlyTheConnectedDeclaredComponentAndRetainsEdgeDirection()
    {
        var service = Node(BackendMapNodeKind.Service, "orders");
        var capability = Node(BackendMapNodeKind.Capability, "sales");
        var evt = Node(BackendMapNodeKind.Event, "placed");
        var other = Node(BackendMapNodeKind.Service, "unrelated");
        BackendMapEdge provides = new(service.Id, BackendMapRelationKind.Provides, capability.Id);
        BackendMapEdge produces = new(service.Id, BackendMapRelationKind.Produces, evt.Id);
        var result = BackendMapGraphCalculator.Query(Query(evt), [service, capability, evt, other], [provides, produces, provides]);
        Assert.NotNull(result);
        Assert.Equal(3, result.Nodes.Count);
        Assert.Equal(2, result.Edges.Count);
        Assert.Contains(produces, result.Edges);
        Assert.DoesNotContain(other, result.Nodes);
    }

    [Fact]
    public void OrphansRemainVisibleWithoutInventedEdges()
    {
        var capability = Node(BackendMapNodeKind.Capability, "standalone");
        var result = BackendMapGraphCalculator.Query(Query(capability), [capability], []);
        Assert.NotNull(result);
        Assert.Single(result.Nodes);
        Assert.Empty(result.Edges);
    }

    [Fact]
    public void RejectsMissingIdentityDanglingEdgesAndAmbiguousVersions()
    {
        var service = Node(BackendMapNodeKind.Service, "orders");
        var missing = Node(BackendMapNodeKind.Event, "missing");
        Assert.Throws<ArgumentException>(() => BackendMapGraphCalculator.Query(Query(service) with { OwnerTeam = "" }, [service], []));
        Assert.Throws<InvalidOperationException>(() => BackendMapGraphCalculator.Query(Query(service), [service], [new(service.Id, BackendMapRelationKind.Produces, missing.Id)]));
        Assert.Throws<InvalidOperationException>(() => BackendMapGraphCalculator.Query(Query(service), [service, service with { Id = new(BackendMapNodeKind.Service, Guid.NewGuid()) }], []));
        Assert.Null(BackendMapGraphCalculator.Query(Query(service) with { VersionNumber = "missing" }, [service], []));
    }

    [Theory]
    [InlineData(BackendMapNodeKind.Service)]
    [InlineData(BackendMapNodeKind.Event)]
    [InlineData(BackendMapNodeKind.Command)]
    [InlineData(BackendMapNodeKind.Api)]
    [InlineData(BackendMapNodeKind.Capability)]
    [InlineData(BackendMapNodeKind.Orchestration)]
    public void ExactRootTypesCanBeQueried(BackendMapNodeKind kind)
    {
        var node = Node(kind, "test");
        Assert.Equal(node, BackendMapGraphCalculator.Query(Query(node), [node], [])!.Root);
    }

    private static BackendMapNode Node(BackendMapNodeKind kind, string key) => new(new(kind, Guid.NewGuid()), key, "1", "team");
    private static BackendMapQuery Query(BackendMapNode node) => new(node.Id.Kind, node.Key, node.VersionNumber, node.OwnerTeam);
}
