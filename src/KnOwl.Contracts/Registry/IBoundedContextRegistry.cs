using KnOwl.Contracts.Artifacts;

namespace KnOwl.Contracts.Registry;

/// <summary>Read access to KnOwl's versioned backend registry.</summary>
public interface IBoundedContextRegistry
{
    /// <summary>Finds an exact bounded context version.</summary>
    Task<BoundedContextRegistration?> GetBoundedContext(
        string contextKey, string versionNumber, CancellationToken cancellationToken = default);

    /// <summary>Finds an exact service version within the specified bounded context version.</summary>
    Task<ServiceRegistration?> GetService(
        Guid boundedContextId, string serviceKey, string versionNumber, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds ownership for an exact event or command version. Returns null for a missing
    /// or unregistered version. An ambiguous contract identity fails explicitly.
    /// </summary>
    Task<ContractOwnership?> GetContractOwner(
        ContractArtifactType contractType, string contractKey, string versionNumber,
        CancellationToken cancellationToken = default);
}
