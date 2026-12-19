using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Design.Core;

namespace KnOwl.ControlPlane.Application;

/// <summary>Submits, decides and explicitly applies immutable contract reviews.</summary>
public interface IContractReviewService
{
    Task<ContractReview> Request(ContractArtifactType kind, Guid versionId, ContractReviewOperation operation, string actor, CancellationToken cancellationToken = default);
    Task<ContractReview> Act(Guid id, long revision, string action, string actor, string? reason = null, CancellationToken cancellationToken = default, string? deploymentVersion = null);
    Task<ContractReview?> Get(Guid id, CancellationToken cancellationToken = default);
    Task<ContractReviewPage> Query(ContractReviewQuery query, CancellationToken cancellationToken = default);
}
