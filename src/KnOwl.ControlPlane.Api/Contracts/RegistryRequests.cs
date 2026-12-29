using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Api.Contracts;

/// <summary>Explicit owner and lifecycle for one bounded-context version.</summary>
public sealed record RegisterContextRequest(string Key, string VersionNumber, string OwnerTeam, RegistryLifecycle Lifecycle);

/// <summary>Explicit owner, lifecycle, and environments for one service version.</summary>
public sealed record RegisterServiceRequest(string Key, string VersionNumber, string OwnerTeam, RegistryLifecycle Lifecycle, IReadOnlyCollection<Guid> EnvironmentIds);

/// <summary>Assigns an exact contract version to a registered context or its service.</summary>
public sealed record AssignContractOwnerRequest(Guid BoundedContextId, Guid? ServiceId);

/// <summary>Explicit owner and maturity for one capability version.</summary>
public sealed record RegisterCapabilityRequest(string Key, string VersionNumber, string OwnerTeam, string Maturity);

/// <summary>Identifies an existing service version that provides a capability.</summary>
public sealed record AddCapabilityProviderRequest(Guid ServiceId);

/// <summary>Identifies a registered service version participating in a contract flow.</summary>
public sealed record ContractFlowServiceRequest(Guid ServiceId);

/// <summary>Explicit orchestration identity and version consuming a contract.</summary>
public sealed record ContractFlowOrchestrationRequest(string Key, string VersionNumber);
