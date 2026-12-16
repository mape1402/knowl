using KnOwl.Contracts.Artifacts;

namespace KnOwl.ControlPlane.Design.Core;

/// <summary>Filters and pages the complete stored review catalog or one version's history.</summary>
public sealed record ContractReviewQuery(
    string? Search = null, ContractArtifactType? Kind = null, Guid? VersionId = null,
    ContractReviewDecision? Decision = null, ContractReviewApplication? Application = null,
    ContractReviewOperation? Operation = null, int Page = 1, int PageSize = 20);
