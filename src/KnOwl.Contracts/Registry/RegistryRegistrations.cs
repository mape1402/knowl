using KnOwl.Contracts.Artifacts;

namespace KnOwl.Contracts.Registry;

/// <summary>Lifecycle declared by the owner of a registered context or service version.</summary>
public enum RegistryLifecycle
{
    Planned = 1,
    Active = 2,
    Deprecated = 3,
    Retired = 4
}

/// <summary>A versioned bounded context and its explicit owner team.</summary>
public sealed record BoundedContextRegistration(
    Guid Id, string Key, string VersionNumber, string OwnerTeam, RegistryLifecycle Lifecycle);

/// <summary>A versioned service and the runtime environments registered for that version.</summary>
public sealed record ServiceRegistration(
    Guid Id, Guid BoundedContextId, string Key, string VersionNumber, string OwnerTeam,
    RegistryLifecycle Lifecycle, IReadOnlyList<Guid> EnvironmentIds);

/// <summary>
/// Ownership of the exact version requested. When Service is present it owns the contract
/// and BoundedContext is its parent. Otherwise the bounded context owns the contract directly.
/// </summary>
public sealed record ContractOwnership(
    ContractArtifactType ContractType, string ContractKey, string VersionNumber,
    BoundedContextRegistration BoundedContext, ServiceRegistration? Service)
{
    public string OwnerTeam => Service?.OwnerTeam ?? BoundedContext.OwnerTeam;
}
