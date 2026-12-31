using KnOwl.Contracts.Auditing;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Auditing.Storage;

/// <summary>Keeps successful evidence in the business save and prevents accidental modification of retained evidence.</summary>
internal sealed class KnOwlAuditPersistence(DbContext database)
{
    internal void Validate()
    {
        database.ChangeTracker.DetectChanges();
        if (database.ChangeTracker.Entries<KnOwlOperationAuditEntry>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Operation audit evidence is append-only.");
    }

    internal void Discard(IReadOnlyList<KnOwlOperationAuditEntry> generated)
    {
        foreach (var entry in generated) database.Entry(entry).State = EntityState.Detached;
    }
}
