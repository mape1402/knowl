namespace KnOwl.Contracts.Registry;

/// <summary>An explicitly owned, versioned entity in the backend inventory.</summary>
public sealed record InventoryVersion(string Kind, Guid Id, string Key, string VersionNumber, string OwnerTeam);

/// <summary>A recorded deprecation and its optional replacement.</summary>
public sealed record VersionDeprecation(InventoryVersion Version, InventoryVersion? Replacement);

/// <summary>A declared dependency: Dependent uses Target.</summary>
public sealed record VersionDependency(InventoryVersion Dependent, InventoryVersion Target);

/// <summary>Known impact based on declared inventory relations, without inferring unrecorded users.</summary>
public sealed record VersionImpact(InventoryVersion Target, IReadOnlyList<InventoryVersion> Dependents);
