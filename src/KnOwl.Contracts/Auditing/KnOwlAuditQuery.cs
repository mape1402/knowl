namespace KnOwl.Contracts.Auditing;

/// <summary>Requests a bounded recent audit export; resource visibility is always enforced separately.</summary>
/// <param name="Take">The maximum number of visible events, from one through one hundred.</param>
/// <param name="ActorId">An optional exact actor filter.</param>
/// <param name="CorrelationId">An optional nonempty correlation GUID.</param>
/// <param name="ResourceKey">An optional canonical ownership root.</param>
/// <param name="IncludeIdentity">Whether authorized identity evidence may accompany visible operations.</param>
public sealed record KnOwlAuditQuery(int Take = 25, string? ActorId = null, Guid? CorrelationId = null,
    string? ResourceKey = null, bool IncludeIdentity = true);
