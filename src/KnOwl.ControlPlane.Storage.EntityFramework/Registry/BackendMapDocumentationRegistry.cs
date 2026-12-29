using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal sealed class BackendMapDocumentationRegistry(KnOwlDbContext db, IBackendMapGraph graph) : IBackendMapDocumentationRegistry
{
    public async Task Link(BackendMapQuery query, Guid versionId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (versionId == Guid.Empty) throw new ArgumentException("An exact documentation version is required.");
        var root = (await graph.Query(query, cancellationToken))?.Root
            ?? throw new InvalidOperationException("The exact inventory version was not found.");
        if (await db.Set<BackendMapDocumentationLink>().AnyAsync(x => x.NodeKind == root.Id.Kind && x.NodeId == root.Id.Id && x.VersionId == versionId, cancellationToken))
            throw new InvalidOperationException("This inventory version already has this documentation association.");
        db.Add(new BackendMapDocumentationLink { NodeKind = root.Id.Kind, NodeId = root.Id.Id, VersionId = versionId });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (BoundedContextRegistryRepository.IsUniqueViolation(error))
        { throw new InvalidOperationException("This inventory version already has this documentation association.", error); }
    }
}
