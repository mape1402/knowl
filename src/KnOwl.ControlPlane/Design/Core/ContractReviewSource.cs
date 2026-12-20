using KnOwl.Contracts.Artifacts;

namespace KnOwl.ControlPlane.Design.Core;

/// <summary>Captures the current version and reservation token used to prepare a review.</summary>
public sealed record ContractReviewSource(
    ContractArtifactType Kind, Guid DefinitionId, Guid VersionId, string ContractKey,
    string Name, string? Description, string VersionNumber, string PayloadSchemaJson,
    string? Comment, ContractVersionStatus Status, long Revision, Guid? ActiveReviewId);
