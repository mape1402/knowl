namespace KnOwl.ControlPlane.Design.Core;

/// <summary>Contains a stable page and total count from the full matching review set.</summary>
public sealed record ContractReviewPage(IReadOnlyList<ContractReviewSummary> Items, int Total, int Page, int PageSize);
