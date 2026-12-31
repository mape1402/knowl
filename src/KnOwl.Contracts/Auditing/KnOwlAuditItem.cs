namespace KnOwl.Contracts.Auditing;

/// <summary>Exposes only allowlisted operation or related identity evidence to an authorized reader.</summary>
/// <param name="Id">The source event identity.</param>
/// <param name="Source">The separate operation or identity stream.</param>
/// <param name="ActorId">The trusted actor.</param>
/// <param name="Action">The recorded action.</param>
/// <param name="Result">The recorded outcome.</param>
/// <param name="OccurredAtUtc">The observation time in UTC.</param>
/// <param name="CorrelationId">The common correlation GUID.</param>
/// <param name="OperationId">The logical operation identity when available.</param>
/// <param name="ResourceType">The product resource category.</param>
/// <param name="ResourceId">The product resource identifier.</param>
/// <param name="ResourceKey">The visible canonical root.</param>
/// <param name="VersionId">The affected version identifier.</param>
/// <param name="ArtifactId">The affected artifact identifier.</param>
public sealed record KnOwlAuditItem(string Id, string Source, string ActorId, string Action, string Result,
    DateTime OccurredAtUtc, Guid CorrelationId, Guid? OperationId = null, string? ResourceType = null,
    string? ResourceId = null, string? ResourceKey = null, string? VersionId = null, string? ArtifactId = null);
