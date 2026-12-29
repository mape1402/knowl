using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Registers explicit participants for an existing contract version.</summary>
public interface IContractFlowRegistryRepository : IContractFlowRegistry
{
    Task SetProducer(ContractArtifactType type, string key, string version, Guid serviceId, CancellationToken cancellationToken = default);
    Task AddServiceConsumer(ContractArtifactType type, string key, string version, Guid serviceId, CancellationToken cancellationToken = default);
    Task AddOrchestrationConsumer(ContractArtifactType type, string key, string version, string orchestrationKey, string orchestrationVersion, CancellationToken cancellationToken = default);
}
