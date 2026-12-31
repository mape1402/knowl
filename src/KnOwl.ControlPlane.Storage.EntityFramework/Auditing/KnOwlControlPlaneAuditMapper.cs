using System.Globalization;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Auditing;
using KnOwl.Contracts.Authorization;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Auditing;

/// <summary>Projects changed product identifiers without copying schemas, descriptions, credentials or exception text.</summary>
internal sealed class KnOwlControlPlaneAuditMapper(KnOwlDbContext database, KnOwlAuditContext context)
{
    private readonly KnOwlResourceKeyFactory _keys = new();
    private readonly Dictionary<Guid, ContractArtifact?> _artifacts = new();

    internal IReadOnlyList<KnOwlOperationAuditEntry> Capture()
    {
        var factory = new KnOwlOperationAuditEntryFactory(context);
        var operationId = context.CurrentOperationId ?? Guid.NewGuid();
        var result = new List<KnOwlOperationAuditEntry>();
        foreach (var entry in database.ChangeTracker.Entries().Where(entry => entry.State is
                     EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray())
        {
            if (entry.Entity is KnOwlOperationAuditEntry) continue;
            foreach (var operation in Operations(entry))
                result.Add(factory.Create(operation, Outcome(entry), operationId));
        }
        return result;
    }

    private IEnumerable<KnOwlAuditOperation> Operations(EntityEntry entry)
    {
        var action = entry.State == EntityState.Added ? "create" : entry.State == EntityState.Deleted ? "delete" : "edit";
        switch (entry.Entity)
        {
            case EventDefinition value:
                yield return Root(action, "event", value.Id, KnOwlResourceKind.EventDefinition, value.Id, "knowl.events.read");
                break;
            case EventVersion value:
                yield return Root(VersionAction(entry, value.Status, action), "event-version", value.Id,
                    KnOwlResourceKind.EventDefinition, value.EventDefinitionId, "knowl.contract-versions.read", value.Id);
                break;
            case CommandDefinition value:
                yield return Root(action, "command", value.Id, KnOwlResourceKind.CommandDefinition, value.Id, "knowl.commands.read");
                break;
            case CommandVersion value:
                yield return Root(VersionAction(entry, value.Status, action), "command-version", value.Id,
                    KnOwlResourceKind.CommandDefinition, value.CommandDefinitionId, "knowl.contract-versions.read", value.Id);
                break;
            case SchemaTypeDefinition value:
                yield return Root(action, "schema-type", value.Id, KnOwlResourceKind.SchemaType, value.Id, "knowl.schema-types.read");
                break;
            case SchemaTypeVersion value:
                yield return Root(action, "schema-type-version", value.Id, KnOwlResourceKind.SchemaType,
                    value.SchemaTypeDefinitionId, "knowl.schema-types.read", value.Id);
                break;
            case ContractFieldMetadataDefinition value:
                yield return Root(action, "metadata-field", value.Id, KnOwlResourceKind.MetadataField, value.Id, "knowl.metadata.read");
                break;
            case ContractFieldMetadataVersion value:
                yield return Root(action, "metadata-field-version", value.Id, KnOwlResourceKind.MetadataField,
                    value.ContractFieldMetadataDefinitionId, "knowl.metadata.read", value.Id);
                break;
            case ContractReview value:
                yield return new(ReviewAction(entry, value, action), "review", value.Id.ToString("N"), "knowl.reviews.read",
                    _keys.Create(value.Kind, value.DefinitionId), value.VersionId.ToString("N"), value.ResultArtifactId?.ToString("N"));
                break;
            case ContractArtifact value:
                yield return new(action, "artifact", value.Id.ToString("N"), "knowl.artifacts.read",
                    _keys.Create(value.ArtifactType, value.DefinitionId), value.VersionId.ToString("N"), value.Id.ToString("N"));
                break;
            case ContractRelease value:
                var artifactIds = database.ContractReleaseItems.Local.Where(item => item.ReleaseId == value.Id)
                    .Select(item => item.ArtifactId).Concat(database.ContractReleaseItems.AsNoTracking()
                        .Where(item => item.ReleaseId == value.Id).Select(item => item.ArtifactId)).Distinct().ToArray();
                if (artifactIds.Length == 0)
                    yield return new(action == "delete" ? action : "release", "release", value.Id.ToString("N"), "knowl.releases.read");
                foreach (var artifactId in artifactIds)
                    yield return ArtifactReference(action == "delete" ? action : "release", "release", value.Id, artifactId);
                break;
            case ContractReleaseItem value:
                yield return ArtifactReference("release", "release-item", value.Id, value.ArtifactId);
                break;
            case ContractReleaseTarget value:
                var deliveryAction = entry.State == EntityState.Modified && Changed(entry, nameof(value.ActivationStatus)) &&
                    value.ActivationStatus == ContractReleaseActivationStatus.Activated ? "apply" : "distribute";
                yield return ArtifactReference(deliveryAction, "release-target", value.Id, value.ArtifactId);
                break;
            case ContractReleaseAttempt value:
                var target = value.ReleaseTarget ?? database.ContractReleaseTargets.Local.FirstOrDefault(item => item.Id == value.ReleaseTargetId)
                    ?? database.ContractReleaseTargets.AsNoTracking().SingleOrDefault(item => item.Id == value.ReleaseTargetId);
                yield return target is null ? Unresolved("distribute", "release-attempt", value.Id, "knowl.releases.read") :
                    ArtifactReference("distribute", "release-attempt", value.Id, target.ArtifactId);
                break;
            case LanguageTypeMappingDefinition value:
                yield return new(action, "language-type-mapping", value.Id.ToString("N"), "knowl.schema-types.read");
                break;
            case LanguageTypeBundleDefinition value:
                yield return new(action, "language-type-bundle", value.Id.ToString("N"), "knowl.schema-types.read");
                break;
            default:
                if (entry.Entity.GetType().Namespace?.StartsWith("KnOwl.ControlPlane.Storage.EntityFramework.Registry", StringComparison.Ordinal) != true)
                    break;
                var id = RegistryId(entry);
                if (id is not null) yield return new(action, entry.Metadata.ClrType.Name, id, "knowl.registry.read");
                break;
        }
    }

    private KnOwlAuditOperation Root(string action, string type, Guid id, KnOwlResourceKind kind, Guid root,
        string permission, Guid? version = null) => new(action, type, id.ToString("N"), permission,
        _keys.Create(kind, root), version?.ToString("N"));

    private KnOwlAuditOperation ArtifactReference(string action, string type, Guid id, Guid artifactId)
    {
        if (!_artifacts.TryGetValue(artifactId, out var artifact))
            _artifacts[artifactId] = artifact = database.ContractArtifacts.Local.FirstOrDefault(item => item.Id == artifactId)
                ?? database.ContractArtifacts.AsNoTracking().SingleOrDefault(item => item.Id == artifactId);
        return artifact is null ? Unresolved(action, type, id, "knowl.releases.read") with { ArtifactId = artifactId.ToString("N") } :
            new(action, type, id.ToString("N"), "knowl.releases.read", _keys.Create(artifact.ArtifactType, artifact.DefinitionId),
                artifact.VersionId.ToString("N"), artifact.Id.ToString("N"));
    }

    private KnOwlAuditOperation Unresolved(string action, string type, Guid id, string permission) =>
        new(action, type, id.ToString("N"), permission, $"knowl/unresolved/{id:N}");

    private bool Changed(EntityEntry entry, string property) => entry.Property(property).IsModified &&
        !Equals(entry.Property(property).OriginalValue, entry.Property(property).CurrentValue);

    private string VersionAction(EntityEntry entry, ContractVersionStatus status, string fallback)
    {
        if (entry.State != EntityState.Modified || !Changed(entry, "Status")) return fallback;
        return status switch
        {
            ContractVersionStatus.InReview => "submit", ContractVersionStatus.Approved => "approve",
            ContractVersionStatus.Deployed => "apply", ContractVersionStatus.Deprecated => "withdraw",
            ContractVersionStatus.Archived => "withdraw", _ => fallback
        };
    }

    private string ReviewAction(EntityEntry entry, ContractReview review, string fallback)
    {
        if (entry.State == EntityState.Added) return "review";
        if (Changed(entry, nameof(review.Decision)))
        {
            if (review.Decision == ContractReviewDecision.Approved) return "approve";
            if (review.Decision == ContractReviewDecision.Rejected) return "reject";
        }
        if (Changed(entry, nameof(review.Application)))
        {
            if (review.Application == ContractReviewApplication.Applied) return "apply";
            if (review.Application == ContractReviewApplication.Aborted) return "abort";
        }
        return fallback;
    }

    private string Outcome(EntityEntry entry) => entry.Entity switch
    {
        ContractReleaseAttempt attempt when !attempt.FinishedAtUtc.HasValue => "attempted",
        ContractReleaseAttempt attempt => attempt.Succeeded ? "succeeded" : "failed",
        ContractReleaseTarget target when target.Status == ContractReleaseTargetStatus.Failed => "failed",
        ContractReleaseTarget target when target.Status == ContractReleaseTargetStatus.Cancelled => "cancelled",
        ContractReleaseTarget target when target.Status is ContractReleaseTargetStatus.Pending or ContractReleaseTargetStatus.AvailableForPull
            or ContractReleaseTargetStatus.PushScheduled or ContractReleaseTargetStatus.InProgress => "attempted",
        _ => "succeeded"
    };

    private string? RegistryId(EntityEntry entry)
    {
        var values = entry.Metadata.FindPrimaryKey()?.Properties.Select(property => entry.Property(property.Name).CurrentValue).ToArray();
        if (values is null || values.Length == 0) return null;
        var parts = values.Select(value => value switch
        {
            Guid id => id.ToString("N"), string text => text, int number => number.ToString(CultureInfo.InvariantCulture),
            long number => number.ToString(CultureInfo.InvariantCulture), _ => null
        }).ToArray();
        if (parts.Any(part => string.IsNullOrWhiteSpace(part) || part.Any(char.IsWhiteSpace) || part.Any(char.IsControl))) return null;
        var result = string.Join(':', parts);
        return result.Length <= 128 ? result : null;
    }
}
