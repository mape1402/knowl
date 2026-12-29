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
