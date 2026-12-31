namespace KnOwl.Contracts.Auditing;

/// <summary>Persists operation events independently of the optional WolfAuth identity store.</summary>
public interface IKnOwlOperationAuditStore
{
    /// <summary>Appends one event without replacing earlier evidence.</summary>
    Task AppendAsync(KnOwlOperationAuditEntry entry, CancellationToken cancellationToken = default);

    /// <summary>Reads a bounded recent window before the application applies resource visibility.</summary>
    Task<IReadOnlyList<KnOwlOperationAuditEntry>> ReadRecentAsync(int take, CancellationToken cancellationToken = default);
}
