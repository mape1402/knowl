using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Distribution.Core;

namespace KnOwl.ControlPlane.Application.Distribution.Artifacts;

/// <summary>
/// Returns already published immutable artifacts through compatibility build entry points. New publication requires Reviews Apply.
/// </summary>
public interface IContractArtifactBuilder
{
    /// <summary>
    /// Returns an existing event artifact; rejects attempts to publish outside Reviews.
    /// </summary>
    Task<ContractArtifact> BuildEventArtifact(Guid versionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the existing command artifact; rejects attempts to publish outside Reviews.
    /// </summary>
    Task<IReadOnlyList<ContractArtifact>> BuildCommandArtifacts(Guid versionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the existing command artifact; rejects attempts to publish outside Reviews.
    /// </summary>
    Task<ContractArtifact> BuildCommandArtifact(Guid versionId, CancellationToken cancellationToken = default);
}

