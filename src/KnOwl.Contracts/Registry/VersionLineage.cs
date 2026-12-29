namespace KnOwl.Contracts.Registry;

/// <summary>An explicitly owned, versioned entity in the backend inventory.</summary>
public sealed record InventoryVersion(string Kind, Guid Id, string Key, string VersionNumber, string OwnerTeam);

/// <summary>A recorded deprecation and its optional replacement.</summary>
public sealed record VersionDeprecation(InventoryVersion Version, InventoryVersion? Replacement);

/// <summary>Recorded deprecations from one exact version through its declared replacements.</summary>
public sealed record VersionLineage(InventoryVersion Target, IReadOnlyList<VersionDeprecation> Deprecations);

/// <summary>A declared dependency: Dependent uses Target.</summary>
public sealed record VersionDependency(InventoryVersion Dependent, InventoryVersion Target);

/// <summary>Known impact based on declared inventory relations, without inferring unrecorded users.</summary>
public sealed record VersionImpact(InventoryVersion Target, IReadOnlyList<InventoryVersion> Dependents)
{
    /// <summary>Orchestration versions referenced by the registry without a local inventory identity.</summary>
    public IReadOnlyList<OrchestrationConsumer> UnresolvedOrchestrations { get; init; } = [];

    /// <summary>Only recorded or derivable relationships are included; external users may be unknown.</summary>
    public bool KnownRelationshipsOnly => true;
}

/// <summary>Identifies one existing inventory version by kind and immutable identifier.</summary>
public sealed record InventoryVersionId(string Kind, Guid Id);

/// <summary>Reads persisted deprecation lineage and known dependency impact.</summary>
public interface IVersionLineageRegistry
{
    Task<VersionLineage> GetLineage(InventoryVersionId version, CancellationToken cancellationToken = default);
    Task<VersionImpact> GetImpact(InventoryVersionId version, CancellationToken cancellationToken = default);
}
