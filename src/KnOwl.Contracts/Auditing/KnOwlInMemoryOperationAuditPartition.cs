using System.Collections.Concurrent;

namespace KnOwl.Contracts.Auditing;

/// <summary>Provides an explicitly selected transient audit store for development hosts and isolated tests.</summary>
public sealed class KnOwlInMemoryOperationAuditPartition : IKnOwlOperationAuditPartition
{
    private readonly ConcurrentDictionary<Guid, KnOwlOperationAuditEntry> _entries = new();

    /// <inheritdoc />
    public Task AppendAsync(KnOwlOperationAuditEntry entry, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(entry);
        if (!_entries.TryAdd(entry.Id, entry with { })) throw new InvalidOperationException("An audit event cannot be replaced.");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<KnOwlOperationAuditEntry>> ReadRecentAsync(int take, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (take is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(take));
        return Task.FromResult<IReadOnlyList<KnOwlOperationAuditEntry>>(_entries.Values
            .OrderByDescending(entry => entry.OccurredAtUtc).Take(take).Select(entry => entry with { }).ToArray());
    }
}
