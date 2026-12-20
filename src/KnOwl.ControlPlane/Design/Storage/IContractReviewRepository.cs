using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Design.Core;

namespace KnOwl.ControlPlane.Design.Storage;

/// <summary>Loads review snapshots and commits guarded lifecycle changes atomically.</summary>
public interface IContractReviewRepository
{
    Task<ContractReviewSource?> GetSource(ContractArtifactType kind, Guid versionId, CancellationToken cancellationToken = default);
    Task<ContractReview?> Get(Guid id, CancellationToken cancellationToken = default);
    Task<ContractReviewPage> Query(ContractReviewQuery query, CancellationToken cancellationToken = default);
    Task Commit(ContractReviewSource source, ContractReview review, long? expectedReviewRevision,
        ContractVersionStatus status, ContractArtifact? artifact = null, CancellationToken cancellationToken = default);
}
