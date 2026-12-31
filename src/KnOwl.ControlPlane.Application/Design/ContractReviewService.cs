using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Auditing;
using KnOwl.ControlPlane.Application.Distribution.Artifacts;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Design.Storage;

namespace KnOwl.ControlPlane.Application;

/// <summary>Coordinates exact submissions and guarded review decisions without premature publication.</summary>
internal sealed class ContractReviewService(
    IContractReviewRepository repository,
    IContractSnapshotValidationService validator,
    ContractArtifactFingerprint fingerprints, KnOwlAuditContext? audit = null) : IContractReviewService
{
    public Task<ContractReview?> Get(Guid id, CancellationToken cancellationToken = default) => repository.Get(id, cancellationToken);
    public Task<ContractReviewPage> Query(ContractReviewQuery query, CancellationToken cancellationToken = default) => repository.Query(query, cancellationToken);

    public async Task<ContractReview> Request(ContractArtifactType kind, Guid versionId, ContractReviewOperation operation,
        string actor, CancellationToken cancellationToken = default)
    {
        EnsureActor(actor);
        if (!Enum.IsDefined(operation)) throw new InvalidOperationException("Unknown review operation.");
        var source = await Source(kind, versionId, cancellationToken);
        if (source.ActiveReviewId is not null) throw new InvalidOperationException("This version already has an active review. Open that review instead.");
        var legacy = operation == ContractReviewOperation.Publish && source.Status is ContractVersionStatus.InReview or ContractVersionStatus.Approved;
        var expected = operation switch
        {
            ContractReviewOperation.Publish => ContractVersionStatus.Draft,
            ContractReviewOperation.Deprecate => ContractVersionStatus.Deployed,
            _ => ContractVersionStatus.Deprecated
        };
        if (source.Status != expected && !legacy) throw new InvalidOperationException($"{operation} requires a {expected} version.");
        if (operation == ContractReviewOperation.Publish)
        {
            var validation = kind == ContractArtifactType.Event
                ? await validator.ValidateEventVersion(versionId, cancellationToken)
                : await validator.ValidateCommandVersion(versionId, cancellationToken);
            if (!validation.IsValid) throw new InvalidOperationException($"Invalid snapshot: {string.Join("; ", validation.Errors)}");
        }
        var review = new ContractReview
        {
            Kind = kind, DefinitionId = source.DefinitionId, VersionId = versionId, ContractKey = source.ContractKey,
            Name = source.Name, Description = source.Description, VersionNumber = source.VersionNumber,
            PayloadSchemaJson = source.PayloadSchemaJson, Comment = source.Comment, Operation = operation,
            SourceStatus = expected, TargetStatus = operation switch
            {
                ContractReviewOperation.Publish => ContractVersionStatus.Deployed,
                ContractReviewOperation.Deprecate => ContractVersionStatus.Deprecated,
                _ => ContractVersionStatus.Archived
            },
            RequestedBy = actor.Trim(), RequestedAtUtc = DateTime.UtcNow,
            Provenance = legacy ? $"Legacy{source.Status}Resubmission" : "ReviewSubmission"
        };
        review.ContentHash = fingerprints.Compute(Artifact(review));
        review.Fingerprint = Fingerprint(review);
        await repository.Commit(source, review, null,
            operation == ContractReviewOperation.Publish ? ContractVersionStatus.InReview : source.Status,
            cancellationToken: cancellationToken);
        return review;
    }

    public async Task<ContractReview> Act(Guid id, long revision, string action, string actor, string? reason = null,
        CancellationToken cancellationToken = default, string? deploymentVersion = null)
    {
        EnsureActor(actor);
        if (reason?.Length > 2000) throw new InvalidOperationException("The reason must contain at most 2,000 characters.");
        var review = await repository.Get(id, cancellationToken) ?? throw new KeyNotFoundException("Review not found.");
        if (review.Revision != revision) throw new InvalidOperationException("This review changed. Reload before acting.");
        if (review.Application != ContractReviewApplication.Pending) throw new InvalidOperationException("This review is already closed.");
        var source = await Source(review.Kind, review.VersionId, cancellationToken);
        if (source.ActiveReviewId != id) throw new InvalidOperationException("This review no longer owns its source version.");
        var reservedStatus = review.Operation == ContractReviewOperation.Publish
            ? review.Decision == ContractReviewDecision.Approved ? ContractVersionStatus.Approved : ContractVersionStatus.InReview
            : review.SourceStatus;
        if (source.Status != reservedStatus || source.PayloadSchemaJson != review.PayloadSchemaJson ||
            source.VersionNumber != review.VersionNumber || source.DefinitionId != review.DefinitionId ||
            Fingerprint(review) != review.Fingerprint || fingerprints.Compute(Artifact(review)) != review.ContentHash)
            throw new InvalidOperationException("The submitted snapshot or reserved source changed. No action was applied.");
        var status = source.Status;
        ContractArtifact? artifact = null;
        switch (action)
        {
            case "approve" when review.Decision == ContractReviewDecision.Pending:
                review.Decision = ContractReviewDecision.Approved;
                Decide(review, actor, reason);
                if (review.Operation == ContractReviewOperation.Publish) status = ContractVersionStatus.Approved;
                break;
            case "reject" when review.Decision == ContractReviewDecision.Pending:
                review.Decision = ContractReviewDecision.Rejected;
                Decide(review, actor, reason);
                Close(review, actor, ContractReviewApplication.Aborted);
                status = review.SourceStatus;
                break;
            case "abort":
                review.AbortReason = reason?.Trim();
                Close(review, actor, ContractReviewApplication.Aborted);
                status = review.SourceStatus;
                break;
            case "apply" when review.Decision == ContractReviewDecision.Approved:
                status = review.TargetStatus;
                if (review.Operation == ContractReviewOperation.Publish)
                {
                    artifact = Artifact(review);
                    var number = string.IsNullOrWhiteSpace(source.VersionNumber) ? deploymentVersion?.Trim() : source.VersionNumber;
                    if (string.IsNullOrWhiteSpace(number) || number.Length > 13 ||
                        !System.Text.RegularExpressions.Regex.IsMatch(number, @"^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$"))
                        throw new InvalidOperationException("Enter a semantic version (major.minor.patch) when deploying this draft.");
                    if (!string.IsNullOrWhiteSpace(source.VersionNumber) && !string.IsNullOrWhiteSpace(deploymentVersion) && number != deploymentVersion.Trim())
                        throw new InvalidOperationException("An existing assigned version cannot be renumbered.");
                    artifact.VersionNumber = number;
                    artifact.ContentHash = fingerprints.Compute(artifact);
                    review.ApplicationNote = $"Deployed as {number}. The reviewed payload snapshot was retained.";
                    review.ResultArtifactId = artifact.Id;
                }
                Close(review, actor, ContractReviewApplication.Applied);
                break;
            default: throw new InvalidOperationException("That action is not available for this review.");
        }
        using var operation = audit?.BeginOperation(action);
        await repository.Commit(source, review, revision, status, artifact, cancellationToken);
        return review;
    }

    private async Task<ContractReviewSource> Source(ContractArtifactType kind, Guid versionId, CancellationToken cancellationToken)
    {
        if (kind is not (ContractArtifactType.Event or ContractArtifactType.Command)) throw new InvalidOperationException("Only Event and Command versions can be reviewed.");
        return await repository.GetSource(kind, versionId, cancellationToken) ?? throw new KeyNotFoundException("Contract version not found.");
    }

    private static ContractArtifact Artifact(ContractReview review) => new()
    {
        ArtifactType = review.Kind, DefinitionId = review.DefinitionId, VersionId = review.VersionId,
        Name = review.Name, Description = review.Description, ContractKey = review.ContractKey,
        VersionNumber = review.VersionNumber, PayloadSchemaJson = review.PayloadSchemaJson,
        SourceStatus = ContractVersionStatus.Deployed.ToString(), CreatedAtUtc = DateTime.UtcNow
    };

    private static string Fingerprint(ContractReview review) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        JsonSerializer.Serialize(new { review.Kind, review.DefinitionId, review.VersionId, review.ContractKey, review.Name,
            review.Description, review.VersionNumber, review.Comment, review.PayloadSchemaJson, review.Operation, review.SourceStatus,
            review.TargetStatus, review.ContentHash })))).ToLowerInvariant();

    private static void EnsureActor(string actor)
    {
        if (string.IsNullOrWhiteSpace(actor) || actor.Length > 256) throw new InvalidOperationException("A requester or reviewer identity of at most 256 characters is required.");
    }
    private static void Decide(ContractReview review, string actor, string? reason)
    {
        review.DecidedBy = actor.Trim(); review.DecidedAtUtc = DateTime.UtcNow; review.DecisionReason = reason?.Trim();
    }
    private static void Close(ContractReview review, string actor, ContractReviewApplication application)
    {
        review.Application = application; review.ClosedBy = actor.Trim(); review.ClosedAtUtc = DateTime.UtcNow;
    }
}
