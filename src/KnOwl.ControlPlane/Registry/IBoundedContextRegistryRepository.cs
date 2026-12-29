using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Registration operations owned by the KnOwl Control Plane.</summary>
public interface IBoundedContextRegistryRepository : IBoundedContextRegistry
{
    Task<BoundedContextRegistration> RegisterBoundedContext(
        string key, string versionNumber, string ownerTeam, RegistryLifecycle lifecycle,
        CancellationToken cancellationToken = default);

    Task<ServiceRegistration> RegisterService(
        Guid boundedContextId, string key, string versionNumber, string ownerTeam, RegistryLifecycle lifecycle,
        IReadOnlyCollection<Guid> environmentIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Assigns an existing numbered contract version to a context or to a service in that context.
    /// An existing ownership assignment cannot be overwritten.
    /// </summary>
    Task AssignContractOwner(
        ContractArtifactType contractType, string contractKey, string versionNumber,
        Guid boundedContextId, Guid? serviceId = null, CancellationToken cancellationToken = default);
}
