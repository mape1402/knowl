using KnOwl.Contracts.Artifacts;

namespace KnOwl.ControlPlane.Design.Core;

/// <summary>Projects queue and history metadata without loading immutable payload documents.</summary>
public sealed record ContractReviewSummary(Guid Id, ContractArtifactType Kind, Guid DefinitionId, Guid VersionId,
    string ContractKey, string Name, string VersionNumber, ContractReviewOperation Operation,
    ContractReviewDecision Decision, ContractReviewApplication Application,
    string RequestedBy, DateTime RequestedAtUtc, Guid? ResultArtifactId);
