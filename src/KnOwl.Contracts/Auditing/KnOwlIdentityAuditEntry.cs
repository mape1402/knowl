namespace KnOwl.Contracts.Auditing;

/// <summary>Projects allowlisted identity evidence while keeping its store and event stream separate.</summary>
/// <param name="Id">The identity event identifier.</param>
/// <param name="ActorId">The trusted actor identifier.</param>
/// <param name="Action">The identity action.</param>
/// <param name="Result">The identity outcome.</param>
/// <param name="OccurredAtUtc">The UTC observation time.</param>
/// <param name="CorrelationId">The common correlation GUID.</param>
/// <param name="ResourceKey">An optional authoritative resource reference.</param>
public sealed record KnOwlIdentityAuditEntry(string Id, string ActorId, string Action, string Result,
    DateTime OccurredAtUtc, Guid CorrelationId, string? ResourceKey = null);
