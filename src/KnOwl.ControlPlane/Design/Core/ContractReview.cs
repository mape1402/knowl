using KnOwl.Contracts.Artifacts;

namespace KnOwl.ControlPlane.Design.Core;

/// <summary>Records one immutable submission and its independent decision and application history.</summary>
public sealed class ContractReview
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public ContractArtifactType Kind { get; set; }
    public Guid DefinitionId { get; set; }
    public Guid VersionId { get; set; }
    public string ContractKey { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string VersionNumber { get; set; } = string.Empty;
    public string? Comment { get; set; }
    public string PayloadSchemaJson { get; set; } = "{}";
    public string ContentHash { get; set; } = string.Empty;
    public string Fingerprint { get; set; } = string.Empty;
    public ContractReviewOperation Operation { get; set; }
    public ContractVersionStatus SourceStatus { get; set; }
    public ContractVersionStatus TargetStatus { get; set; }
    public ContractReviewDecision Decision { get; set; }
    public ContractReviewApplication Application { get; set; }
    public string RequestedBy { get; set; } = string.Empty;
    public DateTime RequestedAtUtc { get; set; }
    public string? DecidedBy { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public string? DecisionReason { get; set; }
    public string? ClosedBy { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public string? AbortReason { get; set; }
    public Guid? ResultArtifactId { get; set; }
    public string? ApplicationNote { get; set; }
    public string Provenance { get; set; } = "ReviewSubmission";
    public long Revision { get; set; }
}
