namespace KnOwl.Contracts.Auditing;

/// <summary>Provides an optional host identity projection without coupling KnOwl to identity persistence.</summary>
public interface IKnOwlIdentityAuditSource
{
    /// <summary>Returns only a bounded, allowlisted recent identity window.</summary>
    Task<IReadOnlyList<KnOwlIdentityAuditEntry>> ReadRecentAsync(int take, CancellationToken cancellationToken = default);
}
