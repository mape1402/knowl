using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Stores explicit deprecations and dependencies between existing inventory versions.</summary>
public interface IVersionLineageRegistryRepository : IVersionLineageRegistry
{
    Task Deprecate(InventoryVersionId version, InventoryVersionId? replacement, CancellationToken cancellationToken = default);
    Task AddDependency(InventoryVersionId dependent, InventoryVersionId target, CancellationToken cancellationToken = default);
}
