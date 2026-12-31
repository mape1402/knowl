using KnOwl.Contracts.Auditing;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.Auditing.Storage;

/// <summary>Uses isolated contexts so a denied attempt cannot commit a caller's pending business changes.</summary>
internal abstract class KnOwlEfAuditPartition<TContext>(Func<TContext> createContext) : IKnOwlOperationAuditPartition
    where TContext : DbContext
{
    /// <inheritdoc />
    public async Task AppendAsync(KnOwlOperationAuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Id == Guid.Empty || entry.OperationId == Guid.Empty || entry.CorrelationId == Guid.Empty ||
            string.IsNullOrWhiteSpace(entry.ActorId) || entry.ActorId.Length > 128 || entry.ActorId.Any(char.IsControl))
            throw new ArgumentException("Audit evidence requires its trusted identity and nonempty event identifiers.", nameof(entry));
        await using var context = createContext();
        context.Set<KnOwlOperationAuditEntry>().Add(entry with { });
        await context.SaveChangesAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<KnOwlOperationAuditEntry>> ReadRecentAsync(int take, CancellationToken cancellationToken = default)
    {
        if (take is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(take));
        await using var context = createContext();
        return await context.Set<KnOwlOperationAuditEntry>().AsNoTracking()
            .OrderByDescending(entry => entry.OccurredAtUtc).Take(take).ToArrayAsync(cancellationToken);
    }
}
