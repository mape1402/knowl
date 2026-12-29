using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Api.Contracts;

/// <summary>Explicit owner and lifecycle for one bounded-context version.</summary>
public sealed record RegisterContextRequest(string Key, string VersionNumber, string OwnerTeam, RegistryLifecycle Lifecycle);

/// <summary>Explicit owner, lifecycle, and environments for one service version.</summary>
public sealed record RegisterServiceRequest(string Key, string VersionNumber, string OwnerTeam, RegistryLifecycle Lifecycle, IReadOnlyCollection<Guid> EnvironmentIds);

/// <summary>Assigns an exact contract version to a registered context or its service.</summary>
public sealed record AssignContractOwnerRequest(Guid BoundedContextId, Guid? ServiceId);
