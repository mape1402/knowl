using KnOwl.Contracts.Artifacts;

namespace KnOwl.Contracts.Registry;

/// <summary>Reads messaging inventory owned by an exact service version.</summary>
public interface IMessagingInventoryRegistry
{
    Task<MessagingRegistration?> GetMessaging(Guid serviceId, string key, string versionNumber, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MessagingRegistration>?> ListMessaging(Guid serviceId, CancellationToken cancellationToken = default);
}

/// <summary>One explicit service-to-channel and versioned-contract relationship.</summary>
public sealed record MessagingRegistration(
    Guid Id, Guid ServiceId, string Key, string VersionNumber, string Role,
    string ChannelKind, string ChannelName, ContractArtifactType ContractType,
    string ContractKey, string ContractVersion, string DeliverySemantics);
