using KnOwl.Contracts.Auditing;
using KnOwl.Contracts.Authorization;
using KnOwl.Runtime.Core;
using KnOwl.Runtime.Distribution;
using KnOwl.Runtime.Storage.EntityFramework.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Runtime.Storage.EntityFramework.Auditing;

/// <summary>Captures runtime activation references without connection secrets or contract payloads.</summary>
internal sealed class KnOwlRuntimeAuditMapper(KnOwlRuntimeDbContext database, KnOwlAuditContext context)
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
            var action = entry.State == EntityState.Deleted ? "delete" : entry.State == EntityState.Added ? "create" : "edit";
            KnOwlAuditOperation? operation = entry.Entity switch
            {
                RuntimeContractArtifact artifact => new(action == "delete" ? action : "apply", "runtime-artifact",
                    artifact.Id.ToString("N"), "knowl.runtime-artifacts.read", keys.Create(artifact.ArtifactType, artifact.DefinitionId),
                    artifact.VersionId.ToString("N"), artifact.SourceArtifactId.ToString("N")),
                RuntimeDesignNode node => new(action, "runtime-design-node", node.Id.ToString("N"), "knowl.runtime-nodes.read"),
                _ => null
            };
            if (operation is not null) result.Add(factory.Create(operation, "succeeded", operationId));
        }
        return result;
    }
}
