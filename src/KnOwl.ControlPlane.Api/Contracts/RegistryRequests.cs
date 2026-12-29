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

/// <summary>Explicit operation details for an existing service version.</summary>
public sealed record RegisterApiOperationRequest(
    string Key, string VersionNumber, string Transport, string? HttpMethod, string? HttpPath, string? Rpc,
    ApiOperationContract? RequestContract, ApiOperationContract? ResponseContract,
    IReadOnlyList<string> AuthenticationRequirements);

/// <summary>OpenAPI JSON or YAML and explicit mappings from schema references to versioned registry contracts.</summary>
public sealed record ImportOpenApiRequest(string Document, IReadOnlyDictionary<string, ApiOperationContract> ContractBindings);

/// <summary>Explicit channel, delivery and contract identity for a service's messaging endpoint.</summary>
public sealed record RegisterMessagingRequest(string Key, string VersionNumber, string Role, string ChannelKind,
    string ChannelName, string ContractType, string ContractKey, string ContractVersion, string DeliverySemantics);

/// <summary>Optional replacement for a deprecated inventory version.</summary>
public sealed record DeprecateVersionRequest(InventoryVersionId? Replacement);

/// <summary>Records that a dependent inventory version uses the target version.</summary>
public sealed record RegisterVersionDependencyRequest(InventoryVersionId Dependent, InventoryVersionId Target);

/// <summary>Compares explicitly identified runtime observations against the selected designed graph.</summary>
public sealed record ReconcileRuntimeLineageRequest(BackendMapQuery Query, IReadOnlyList<BackendMapEdge> Observations);

/// <summary>Explicit identity and ownership for a versioned backend-map orchestration.</summary>
public sealed record RegisterBackendMapOrchestrationRequest(string Key, string VersionNumber, string OwnerTeam);

/// <summary>Identifies an explicitly registered child orchestration version.</summary>
public sealed record LinkBackendMapChildRequest(Guid ChildId);

/// <summary>Associates an exact inventory version with an exact documentation page version.</summary>
public sealed record LinkBackendMapDocumentationRequest(BackendMapQuery Query, BackendMapDocumentationReference Documentation);
