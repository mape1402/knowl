using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal sealed class BackendMapOrchestrationRegistry(KnOwlDbContext db) : IBackendMapOrchestrationRegistry
{
    public async Task<BackendMapNode> Register(string key, string versionNumber, string ownerTeam, CancellationToken cancellationToken = default)
    {
        if (!Valid(key, 100) || !Valid(versionNumber, 64) || !Valid(ownerTeam, 100))
            throw new ArgumentException("An exact key, version and owner are required.");
        if (await db.Set<BackendMapOrchestrationVersion>().AnyAsync(x => x.Key == key && x.VersionNumber == versionNumber, cancellationToken))
            throw new InvalidOperationException("This orchestration version is already registered.");
        var entity = new BackendMapOrchestrationVersion { Key = key, VersionNumber = versionNumber, OwnerTeam = ownerTeam };
        db.Add(entity);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (BoundedContextRegistryRepository.IsUniqueViolation(error))
        { throw new InvalidOperationException("This orchestration version is already registered.", error); }
        return new(new(BackendMapNodeKind.Orchestration, entity.Id), entity.Key, entity.VersionNumber, entity.OwnerTeam);
    }

    private static bool Valid(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) && value == value.Trim() && value.Length <= maximum;
}
