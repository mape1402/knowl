using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Registers messaging relationships for a known service and contract version.</summary>
public interface IMessagingInventoryRegistryRepository : IMessagingInventoryRegistry
{
    Task<MessagingRegistration> RegisterMessaging(MessagingRegistration registration, CancellationToken cancellationToken = default);
}
