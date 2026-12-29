using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal sealed class BoundedContextVersion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Key { get; init; }
    public required string VersionNumber { get; init; }
    public required string OwnerTeam { get; init; }
    public required RegistryLifecycle Lifecycle { get; init; }

    public BoundedContextRegistration ToRegistration() => new(Id, Key, VersionNumber, OwnerTeam, Lifecycle);
}

internal sealed class ServiceVersion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid BoundedContextId { get; init; }
    public required string Key { get; init; }
    public required string VersionNumber { get; init; }
    public required string OwnerTeam { get; init; }
    public required RegistryLifecycle Lifecycle { get; init; }
}

internal sealed class ServiceEnvironment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ServiceId { get; init; }
    public required Guid EnvironmentId { get; init; }
}

internal sealed class ContractOwnerAssignment
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required ContractArtifactType ContractType { get; init; }
    public required Guid ContractVersionId { get; init; }
    public Guid? EventVersionId { get; init; }
    public Guid? CommandVersionId { get; init; }
    public required Guid BoundedContextId { get; init; }
    public Guid? ServiceId { get; init; }
}

internal sealed class CapabilityVersion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Key { get; init; }
    public required string VersionNumber { get; init; }
    public required string OwnerTeam { get; init; }
    public required string Maturity { get; init; }
}

internal sealed class BackendMapOrchestrationVersion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Key { get; init; }
    public required string VersionNumber { get; init; }
    public required string OwnerTeam { get; init; }
}

internal sealed class BackendMapOrchestrationCall
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ParentId { get; init; }
    public required Guid ChildId { get; init; }
}

internal sealed class BackendMapDocumentationLink
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required BackendMapNodeKind NodeKind { get; init; }
    public required Guid NodeId { get; init; }
    public required string SpaceKey { get; init; }
    public required string TopicKey { get; init; }
    public required string PageKey { get; init; }
    public required string VersionNumber { get; init; }
}

internal sealed class CapabilityProvider
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid CapabilityId { get; init; }
    public required Guid ServiceId { get; init; }
}

internal sealed class ContractFlowParticipant
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required ContractArtifactType ContractType { get; init; }
    public required Guid ContractVersionId { get; init; }
    public Guid? EventVersionId { get; init; }
    public Guid? CommandVersionId { get; init; }
    public required string Role { get; init; }
    public Guid? ServiceId { get; init; }
    public string? OrchestrationKey { get; init; }
    public string? OrchestrationVersion { get; init; }
}

internal sealed class ApiOperationVersion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ServiceId { get; init; }
    public required string Key { get; init; }
    public required string VersionNumber { get; init; }
    public required string Transport { get; init; }
    public string? HttpMethod { get; init; }
    public string? HttpPath { get; init; }
    public string? Rpc { get; init; }
    public string? RequestContractJson { get; init; }
    public string? ResponseContractJson { get; init; }
    public required string AuthenticationRequirementsJson { get; init; }
}

internal sealed class MessagingEndpointVersion
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required Guid ServiceId { get; init; }
    public required string Key { get; init; }
    public required string VersionNumber { get; init; }
    public required string Role { get; init; }
    public required string ChannelKind { get; init; }
    public required string ChannelName { get; init; }
    public required ContractArtifactType ContractType { get; init; }
    public required Guid ContractVersionId { get; init; }
    public Guid? EventVersionId { get; init; }
    public Guid? CommandVersionId { get; init; }
    public required string ContractKey { get; init; }
    public required string ContractVersion { get; init; }
    public required string DeliverySemantics { get; init; }
}

internal sealed class InventoryDeprecation
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Kind { get; init; }
    public required Guid VersionId { get; init; }
    public Guid? ReplacementId { get; init; }
}

internal sealed class InventoryDependency
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string DependentKind { get; init; }
    public required Guid DependentId { get; init; }
    public required string TargetKind { get; init; }
    public required Guid TargetId { get; init; }
}
