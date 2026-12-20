using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Design.Core;

namespace KnOwl.ControlPlane.WebUI;

/// <summary>Composes version-specific review entry points and recent retained attempts.</summary>
public sealed record ContractReviewVersionOptions(ContractArtifactType Kind, Guid DefinitionId, Guid VersionId,
    ContractVersionStatus Status, Guid? ActiveReviewId, IReadOnlyList<ContractReviewSummary> History);
