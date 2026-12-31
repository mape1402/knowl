using KnOwl.Contracts.Auditing;
using KnOwl.Contracts.Authorization;
using KnOwl.Documentation.Storage.EntityFramework.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Documentation.Storage.EntityFramework.Auditing;

/// <summary>Resolves documentation ownership while excluding document bodies, blobs and asset contents.</summary>
internal sealed class KnOwlDocumentationAuditMapper(KnOwlDocumentationDbContext database, KnOwlAuditContext context)
{
    internal IReadOnlyList<KnOwlOperationAuditEntry> Capture()
    {
        var factory = new KnOwlOperationAuditEntryFactory(context);
        var keys = new KnOwlResourceKeyFactory();
        var operationId = context.CurrentOperationId ?? Guid.NewGuid();
        var result = new List<KnOwlOperationAuditEntry>();
        foreach (var entry in database.ChangeTracker.Entries().Where(entry => entry.State is
                     EntityState.Added or EntityState.Modified or EntityState.Deleted).ToArray())
        {
            var action = entry.State == EntityState.Added ? "create" : entry.State == EntityState.Deleted ? "delete" : "edit";
            Guid id, spaceId;
            Guid? versionId = null, artifactId = null;
            string type;
            switch (entry.Entity)
            {
                case DocumentationSpace space: id = space.Id; spaceId = space.Id; type = "documentation-space"; break;
                case DocumentationTopic topic: id = topic.Id; spaceId = topic.SpaceId; type = "documentation-topic"; break;
                case DocumentationPage page: id = page.Id; spaceId = SpaceForTopic(page.TopicId); type = "documentation-page"; break;
                case DocumentationPageVersion version:
                    id = version.Id; versionId = version.Id; spaceId = SpaceForPage(version.PageId); type = "documentation-version";
                    if (entry.State == EntityState.Modified && entry.Property(nameof(version.Status)).IsModified)
                        action = version.Status == DocPageVersionStatus.Published ? "publish" :
                            version.Status == DocPageVersionStatus.Archived ? "withdraw" : action;
                    break;
                case DocumentationAsset asset:
                    id = asset.Id; versionId = asset.PageVersionId; artifactId = asset.Id;
                    spaceId = SpaceForVersion(asset.PageVersionId); type = "documentation-asset"; break;
                default: continue;
            }
            var root = spaceId == Guid.Empty ? $"knowl/unresolved/{id:N}" : keys.Create(KnOwlResourceKind.DocumentationSpace, spaceId);
            result.Add(factory.Create(new(action, type, id.ToString("N"), "knowl.documentation.read", root,
                versionId?.ToString("N"), artifactId?.ToString("N")), "succeeded", operationId));
        }
        return result;
    }

    private Guid SpaceForTopic(Guid id) => (database.Topics.Local.FirstOrDefault(item => item.Id == id)
        ?? database.Topics.AsNoTracking().SingleOrDefault(item => item.Id == id))?.SpaceId ?? Guid.Empty;

    private Guid SpaceForPage(Guid id)
    {
        var page = database.Pages.Local.FirstOrDefault(item => item.Id == id)
            ?? database.Pages.AsNoTracking().SingleOrDefault(item => item.Id == id);
        return page is null ? Guid.Empty : SpaceForTopic(page.TopicId);
    }

    private Guid SpaceForVersion(Guid id)
    {
        var version = database.PageVersions.Local.FirstOrDefault(item => item.Id == id)
            ?? database.PageVersions.AsNoTracking().SingleOrDefault(item => item.Id == id);
        return version is null ? Guid.Empty : SpaceForPage(version.PageId);
    }
}
