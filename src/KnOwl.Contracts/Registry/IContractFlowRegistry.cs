using KnOwl.Contracts.Artifacts;

namespace KnOwl.Contracts.Registry;

/// <summary>Reads the declared participants for an exact event or command version.</summary>
public interface IContractFlowRegistry
{
    /// <summary>Returns null when the exact contract version does not exist.</summary>
    Task<ContractFlow?> GetContractFlow(
        ContractArtifactType contractType, string contractKey, string versionNumber,
        CancellationToken cancellationToken = default);
}

/// <summary>An explicitly identified orchestration version that consumes a contract.</summary>
public sealed record OrchestrationConsumer(string Key, string VersionNumber);

/// <summary>Declared flow participants; absent relationships are never inferred.</summary>
public sealed record ContractFlow(
    ContractArtifactType ContractType, string ContractKey, string VersionNumber,
    ContractOwnership? Owner, ServiceRegistration? Producer, IReadOnlyList<ServiceRegistration> ConsumingServices,
    IReadOnlyList<OrchestrationConsumer> ConsumingOrchestrations)
{
    /// <summary>A contract without a declared producer is orphaned.</summary>
    public bool IsOrphan => Producer is null;
}
