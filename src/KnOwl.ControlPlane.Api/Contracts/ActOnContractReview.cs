namespace KnOwl.ControlPlane.Api.Contracts;

/// <summary>Includes the displayed revision so stale review actions cannot overwrite a newer decision.</summary>
public sealed record ActOnContractReview(long Revision, string Action, string? Reason = null, string? DeploymentVersion = null);
