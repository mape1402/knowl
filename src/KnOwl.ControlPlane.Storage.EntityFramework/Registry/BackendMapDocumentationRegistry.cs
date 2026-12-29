using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal sealed class BackendMapDocumentationRegistry(KnOwlDbContext db, IBackendMapGraph graph) : IBackendMapDocumentationRegistry
{
    public async Task Link(BackendMapQuery query, BackendMapDocumentationReference documentation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(documentation);
        if (!Segment(documentation.SpaceKey, 120) || !Segment(documentation.TopicKey, 120) ||
            !Segment(documentation.PageKey, 120) || !Segment(documentation.VersionNumber, 50) || documentation.VersionNumber == "latest")
            throw new ArgumentException("An exact documentation page version is required.");
        var root = (await graph.Query(query, cancellationToken))?.Root
            ?? throw new InvalidOperationException("The exact inventory version was not found.");
        if (await db.Set<BackendMapDocumentationLink>().AnyAsync(x => x.NodeKind == root.Id.Kind && x.NodeId == root.Id.Id, cancellationToken))
            throw new InvalidOperationException("This inventory version already has a documentation association.");
        db.Add(new BackendMapDocumentationLink { NodeKind = root.Id.Kind, NodeId = root.Id.Id, SpaceKey = documentation.SpaceKey,
            TopicKey = documentation.TopicKey, PageKey = documentation.PageKey, VersionNumber = documentation.VersionNumber });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (BoundedContextRegistryRepository.IsUniqueViolation(error))
        { throw new InvalidOperationException("This inventory version already has a documentation association.", error); }
    }

    private static bool Segment(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) && value == value.Trim() &&
        value.Length <= maximum && value is not "." and not ".." && !value.Any(c => c is '/' or '\\' || char.IsControl(c));
}
