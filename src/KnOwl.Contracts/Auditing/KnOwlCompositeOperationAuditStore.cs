namespace KnOwl.Contracts.Auditing;

/// <summary>Combines host partitions without copying identity records into an operation database.</summary>
public sealed class KnOwlCompositeOperationAuditStore(IEnumerable<IKnOwlOperationAuditPartition> partitions)
    : IKnOwlOperationAuditStore
{
    private readonly IKnOwlOperationAuditPartition[] _partitions = partitions.ToArray();

    /// <inheritdoc />
    public Task AppendAsync(KnOwlOperationAuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var target = _partitions.FirstOrDefault(partition => partition.CanAppend)
            ?? throw new InvalidOperationException("Configure a KnOwl operation audit store before executing audited operations.");
        return target.AppendAsync(entry, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<KnOwlOperationAuditEntry>> ReadRecentAsync(int take, CancellationToken cancellationToken = default)
    {
        if (take is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(take));
        if (_partitions.Length == 0) throw new InvalidOperationException("Configure a KnOwl operation audit store before querying audit.");
        var entries = new List<KnOwlOperationAuditEntry>();
        foreach (var partition in _partitions)
            entries.AddRange(await partition.ReadRecentAsync(take, cancellationToken));
        return entries.DistinctBy(entry => entry.Id).OrderByDescending(entry => entry.OccurredAtUtc).Take(take).ToArray();
    }
}
