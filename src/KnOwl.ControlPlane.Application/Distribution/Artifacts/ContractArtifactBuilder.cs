using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Distribution.Storage;

namespace KnOwl.ControlPlane.Application.Distribution.Artifacts;

/// <summary>Preserves legacy build endpoints as retrieval aliases; Reviews owns publication.</summary>
internal sealed class ContractArtifactBuilder(IContractArtifactRepository artifacts) : IContractArtifactBuilder
{
    public Task<ContractArtifact> BuildEventArtifact(Guid versionId, CancellationToken cancellationToken = default)
        => Retrieve(ContractArtifactType.Event, versionId, cancellationToken);

    public Task<ContractArtifact> BuildCommandArtifact(Guid versionId, CancellationToken cancellationToken = default)
        => Retrieve(ContractArtifactType.Command, versionId, cancellationToken);

    public async Task<IReadOnlyList<ContractArtifact>> BuildCommandArtifacts(Guid versionId, CancellationToken cancellationToken = default)
        => [await BuildCommandArtifact(versionId, cancellationToken)];

    private async Task<ContractArtifact> Retrieve(ContractArtifactType kind, Guid versionId, CancellationToken cancellationToken)
        => await artifacts.GetBySourceVersion(kind, versionId, cancellationToken)
            ?? throw new InvalidOperationException("Publication requires an approved contract review and explicit Apply. This endpoint only returns an already published artifact.");
}
