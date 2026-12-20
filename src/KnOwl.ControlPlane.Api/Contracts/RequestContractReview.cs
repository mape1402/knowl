using KnOwl.ControlPlane.Design.Core;

namespace KnOwl.ControlPlane.Api.Contracts;

/// <summary>Requests a lifecycle review for an already assigned contract version.</summary>
public sealed record RequestContractReview(ContractReviewOperation Operation);
