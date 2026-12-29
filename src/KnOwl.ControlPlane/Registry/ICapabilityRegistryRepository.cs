using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Registers capability versions and explicit service providers.</summary>
public interface ICapabilityRegistryRepository : ICapabilityRegistry
{
    Task<CapabilityRegistration> RegisterCapability(string key, string versionNumber, string ownerTeam, string maturity, CancellationToken cancellationToken = default);
    Task AddProvider(Guid capabilityId, Guid serviceId, CancellationToken cancellationToken = default);
}
