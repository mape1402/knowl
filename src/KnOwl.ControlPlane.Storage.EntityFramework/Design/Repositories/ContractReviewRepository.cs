using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Design.Storage;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Design.Repositories;

/// <summary>Persists review reservations, lifecycle changes and publication in one optimistic transaction.</summary>
public sealed class ContractReviewRepository(KnOwlDbContext db) : IContractReviewRepository
{
    public async Task<ContractReviewSource?> GetSource(ContractArtifactType kind, Guid versionId, CancellationToken cancellationToken = default)
    {
        if (kind == ContractArtifactType.Event)
        {
            var version = await db.EventVersions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == versionId, cancellationToken);
            if (version is null) return null;
            var definition = await db.Events.AsNoTracking().FirstOrDefaultAsync(x => x.Id == version.EventDefinitionId, cancellationToken);
            if (definition is null) throw new InvalidOperationException("The source definition is unavailable.");
            return new(kind, definition.Id, version.Id, definition.Key, definition.Name, definition.Description, version.VersionNumber,
                version.PayloadSchemaJson, version.Comment, version.Status, version.Revision, version.ActiveReviewId);
        }
        if (kind != ContractArtifactType.Command) throw new InvalidOperationException("Unsupported review target.");
        var command = await db.CommandVersions.AsNoTracking().FirstOrDefaultAsync(x => x.Id == versionId, cancellationToken);
        if (command is null) return null;
        var parent = await db.Commands.AsNoTracking().FirstOrDefaultAsync(x => x.Id == command.CommandDefinitionId, cancellationToken);
        if (parent is null) throw new InvalidOperationException("The source definition is unavailable.");
        return new(kind, parent.Id, command.Id, parent.Key, parent.Name, parent.Description, command.VersionNumber,
            CommandArtifactPayloadDocument.Compose(command.PayloadSchemaJson, command.ReplyPayloadSchemaJson),
            command.Comment, command.Status, command.Revision, command.ActiveReviewId);
    }

    public Task<ContractReview?> Get(Guid id, CancellationToken cancellationToken = default)
        => db.ContractReviews.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<ContractReviewPage> Query(ContractReviewQuery query, CancellationToken cancellationToken = default)
    {
        var source = db.ContractReviews.AsNoTracking().AsQueryable();
        if (query.Kind is { } kind) source = source.Where(x => x.Kind == kind);
        if (query.VersionId is { } version) source = source.Where(x => x.VersionId == version);
        if (query.Decision is { } decision) source = source.Where(x => x.Decision == decision);
        if (query.Application is { } application) source = source.Where(x => x.Application == application);
        if (query.Operation is { } operation) source = source.Where(x => x.Operation == operation);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim().ToLowerInvariant();
            source = source.Where(x => x.Name.ToLower().Contains(search) || x.ContractKey.ToLower().Contains(search) ||
                x.VersionNumber.ToLower().Contains(search) || x.RequestedBy.ToLower().Contains(search));
        }
        var count = await source.CountAsync(cancellationToken);
        var size = Math.Clamp(query.PageSize, 1, 100);
        var page = Math.Clamp(query.Page, 1, Math.Max(1, (int)Math.Ceiling(count / (double)size)));
        var ordered = query.Sort switch
        {
            ContractReviewSort.Name => query.Descending ? source.OrderByDescending(x => x.Name) : source.OrderBy(x => x.Name),
            ContractReviewSort.Key => query.Descending ? source.OrderByDescending(x => x.ContractKey) : source.OrderBy(x => x.ContractKey),
            ContractReviewSort.Contract => query.Descending ? source.OrderByDescending(x => x.Kind) : source.OrderBy(x => x.Kind),
            ContractReviewSort.Version => query.Descending ? source.OrderByDescending(x => x.VersionNumber) : source.OrderBy(x => x.VersionNumber),
            ContractReviewSort.Operation => query.Descending ? source.OrderByDescending(x => x.Operation) : source.OrderBy(x => x.Operation),
            ContractReviewSort.Decision => query.Descending ? source.OrderByDescending(x => x.Decision) : source.OrderBy(x => x.Decision),
            ContractReviewSort.Application => query.Descending ? source.OrderByDescending(x => x.Application) : source.OrderBy(x => x.Application),
            _ => query.Descending ? source.OrderByDescending(x => x.RequestedAtUtc) : source.OrderBy(x => x.RequestedAtUtc)
        };
        var items = await ordered.ThenBy(x => x.Id)
            .Skip((page - 1) * size).Take(size)
            .Select(x => new ContractReviewSummary(x.Id, x.Kind, x.DefinitionId, x.VersionId, x.ContractKey, x.Name,
                x.VersionNumber, x.Operation, x.Decision, x.Application, x.RequestedBy, x.RequestedAtUtc, x.ResultArtifactId))
            .ToListAsync(cancellationToken);
        return new(items, count, page, size);
    }

    public async Task Commit(ContractReviewSource source, ContractReview review, long? expectedReviewRevision,
        ContractVersionStatus status, ContractArtifact? artifact = null, CancellationToken cancellationToken = default)
    {
        try
        {
            if (db.Database.AutoTransactionBehavior == AutoTransactionBehavior.Never)
                throw new InvalidOperationException("Contract Reviews requires transactional storage; automatic transactions cannot be disabled.");
            var fresh = await GetSource(source.Kind, source.VersionId, cancellationToken)
                ?? throw new InvalidOperationException("The source version is unavailable.");
            if (fresh != source) throw new InvalidOperationException("The source changed. Reload before acting.");
            var active = review.Application == ContractReviewApplication.Pending ? review.Id : (Guid?)null;
            if (expectedReviewRevision is null)
            {
                if (source.ActiveReviewId is not null) throw new InvalidOperationException("This version already has an active review.");
                db.ContractReviews.Add(review);
            }
            else
            {
                if (source.ActiveReviewId != review.Id) throw new InvalidOperationException("The review reservation changed.");
                db.ContractReviews.Attach(review);
                db.Entry(review).State = EntityState.Modified;
                db.Entry(review).Property(x => x.Revision).OriginalValue = expectedReviewRevision.Value;
                review.Revision = checked(expectedReviewRevision.Value + 1);
            }

            if (source.Kind == ContractArtifactType.Event)
            {
                var version = await db.EventVersions.FirstAsync(x => x.Id == source.VersionId, cancellationToken);
                if (version.Revision != source.Revision) throw new InvalidOperationException("The source version changed.");
                version.Status = status; version.ActiveReviewId = active; version.UpdatedAtUtc = DateTime.UtcNow;
                if (artifact is not null) version.VersionNumber = artifact.VersionNumber;
                SetTimestamps(version, source.Status, status);
                db.Entry(version).Property(x => x.Revision).IsModified = true;
            }
            else
            {
                var version = await db.CommandVersions.FirstAsync(x => x.Id == source.VersionId, cancellationToken);
                if (version.Revision != source.Revision) throw new InvalidOperationException("The source version changed.");
                version.Status = status; version.ActiveReviewId = active; version.UpdatedAtUtc = DateTime.UtcNow;
                if (artifact is not null) version.VersionNumber = artifact.VersionNumber;
                SetTimestamps(version, source.Status, status);
                db.Entry(version).Property(x => x.Revision).IsModified = true;
            }

            if (artifact is not null)
            {
                var existing = await db.ContractArtifacts.AsNoTracking().FirstOrDefaultAsync(x =>
                    x.ArtifactType == artifact.ArtifactType && (x.VersionId == artifact.VersionId ||
                    (x.ContractKey == artifact.ContractKey && x.VersionNumber == artifact.VersionNumber)), cancellationToken);
                if (existing is not null)
                {
                    if (existing.ContentHash != artifact.ContentHash) throw new InvalidOperationException("An immutable artifact already exists with different content.");
                    review.ResultArtifactId = existing.Id;
                    if (existing.SourceStatus == ContractVersionStatus.Approved.ToString())
                    {
                        db.ContractArtifacts.Attach(existing);
                        existing.SourceStatus = ContractVersionStatus.Deployed.ToString();
                        review.ApplicationNote = "Explicit Apply activated the pre-existing Approved artifact. Its identity, payload, hash, original presentation metadata and creation time were retained.";
                    }
                    else if (existing.SourceStatus != ContractVersionStatus.Deployed.ToString())
                        throw new InvalidOperationException("The existing artifact has unsupported legacy publication metadata. Reconcile its provenance before applying this review.");
                    else review.ApplicationNote = "Reused the matching published artifact, retaining its original presentation metadata and creation time.";
                }
                else db.ContractArtifacts.Add(artifact);
            }
            if (review.Operation != ContractReviewOperation.Publish)
            {
                var published = await db.ContractArtifacts.AsNoTracking().FirstOrDefaultAsync(x => x.VersionId == source.VersionId &&
                    (x.ArtifactType == source.Kind || (source.Kind == ContractArtifactType.Command && x.ArtifactType == ContractArtifactType.CommandRequest)), cancellationToken);
                if (published is null) throw new InvalidOperationException("This lifecycle operation requires an existing published artifact. Recover legacy publication explicitly first.");
                if (review.Application == ContractReviewApplication.Applied) review.ResultArtifactId = published.Id;
            }

            // One SaveChanges owns the version reservation, review history and optional publication.
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            db.ChangeTracker.Clear();
            throw new InvalidOperationException("A competing change completed first. Reload the version and review.", ex);
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            if (ex is InvalidOperationException or KeyNotFoundException or OperationCanceledException) throw;
            throw new InvalidOperationException("The atomic review change could not be confirmed. Reload the review and artifact before retrying.", ex);
        }
    }

    private static void SetTimestamps(EventVersion version, ContractVersionStatus previous, ContractVersionStatus status)
    {
        if (previous == status) return;
        switch (status)
        {
            case ContractVersionStatus.InReview: version.InReviewAtUtc = DateTime.UtcNow; break;
            case ContractVersionStatus.Approved: version.ApprovedAtUtc = DateTime.UtcNow; break;
            case ContractVersionStatus.Deployed: version.DeployedAtUtc = DateTime.UtcNow; break;
            case ContractVersionStatus.Deprecated: version.DeprecatedAtUtc = DateTime.UtcNow; break;
            case ContractVersionStatus.Archived: version.ArchivedAtUtc = DateTime.UtcNow; break;
        }
    }
    private static void SetTimestamps(CommandVersion version, ContractVersionStatus previous, ContractVersionStatus status)
    {
        if (previous == status) return;
        switch (status)
        {
            case ContractVersionStatus.InReview: version.InReviewAtUtc = DateTime.UtcNow; break;
            case ContractVersionStatus.Approved: version.ApprovedAtUtc = DateTime.UtcNow; break;
            case ContractVersionStatus.Deployed: version.DeployedAtUtc = DateTime.UtcNow; break;
            case ContractVersionStatus.Deprecated: version.DeprecatedAtUtc = DateTime.UtcNow; break;
            case ContractVersionStatus.Archived: version.ArchivedAtUtc = DateTime.UtcNow; break;
        }
    }
}
