using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;

namespace KnOwl.Tests;

public sealed class RuntimeLineageReconcilerTests
{
    [Fact]
    public void SeparatesMatchedRelationsDriftAndUnlinkedChildrenWithoutChangingTheMap()
    {
        var service = Item(BackendMapNodeKind.Service, "orders");
        var evt = Item(BackendMapNodeKind.Event, "placed");
        var orchestration = Item(BackendMapNodeKind.Orchestration, "parent");
        var child = Item(BackendMapNodeKind.Orchestration, "unlinked-child");
        var expected = new BackendMapEdge(service.Id, BackendMapRelationKind.Produces, evt.Id);
        var unexpected = new BackendMapEdge(service.Id, BackendMapRelationKind.Consumes, evt.Id);
        var unlinked = new BackendMapEdge(orchestration.Id, BackendMapRelationKind.CallsChild, child.Id);
        var designed = new BackendMapGraph(service, [service, evt, orchestration], [expected]);
        var result = RuntimeLineageReconciler.Compare(designed, [expected, expected, unexpected, unlinked]);
        Assert.Equal(expected, Assert.Single(result.Matched));
        Assert.Equal(2, result.Drift.Count);
        Assert.Equal([RuntimeLineageDriftKind.UndeclaredRelationship], result.Drift[0].Reasons);
        Assert.Equal([RuntimeLineageDriftKind.UnknownTarget, RuntimeLineageDriftKind.UnlinkedChild], result.Drift[1].Reasons);
        Assert.Single(designed.Edges);
    }

    [Fact]
    public void RejectsDanglingDesignedRelationsAndMissingObservedIdentities()
    {
        var service = Item(BackendMapNodeKind.Service, "orders");
        var other = Item(BackendMapNodeKind.Event, "placed");
        var edge = new BackendMapEdge(service.Id, BackendMapRelationKind.Produces, other.Id);
        Assert.Throws<InvalidOperationException>(() => RuntimeLineageReconciler.Compare(new(service, [service], [edge]), []));
        var invalid = edge with { To = new(BackendMapNodeKind.Event, Guid.Empty) };
        Assert.Throws<ArgumentException>(() => RuntimeLineageReconciler.Compare(new(service, [service], []), [invalid]));
    }

    [Fact]
    public void MissingObservationsDoNotAssertThatDesignedRelationsDrifted()
    {
        var first = Item(BackendMapNodeKind.Service, "orders");
        var second = Item(BackendMapNodeKind.Event, "placed");
        var designed = new BackendMapGraph(first, [first, second], [new(first.Id, BackendMapRelationKind.Produces, second.Id)]);
        var result = RuntimeLineageReconciler.Compare(designed, []);
        Assert.Empty(result.Matched);
        Assert.Empty(result.Drift);
    }

    private static BackendMapNode Item(BackendMapNodeKind kind, string key) => new(new(kind, Guid.NewGuid()), key, "1", "owner");
}
