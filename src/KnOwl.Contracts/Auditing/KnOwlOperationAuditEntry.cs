namespace KnOwl.Contracts.Auditing;

/// <summary>Stores an append-only product outcome with allowlisted references and a real host actor.</summary>
public sealed record KnOwlOperationAuditEntry
{
    /// <summary>Gets or sets the immutable audit event identity.</summary>
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>Gets or sets the logical operation identity shared by its affected roots.</summary>
    public Guid OperationId { get; set; }
    /// <summary>Gets or sets the trusted actor identifier.</summary>
    public string ActorId { get; set; } = string.Empty;
    /// <summary>Gets or sets the product action.</summary>
    public string Action { get; set; } = string.Empty;
    /// <summary>Gets or sets the resource category.</summary>
    public string ResourceType { get; set; } = string.Empty;
    /// <summary>Gets or sets the product resource identifier.</summary>
    public string ResourceId { get; set; } = string.Empty;
    /// <summary>Gets or sets the canonical owning root when the resource has ownership.</summary>
    public string? ResourceKey { get; set; }
    /// <summary>Gets or sets the server-selected resource visibility permission.</summary>
    public string ViewPermission { get; set; } = string.Empty;
    /// <summary>Gets or sets the affected version identifier.</summary>
    public string? VersionId { get; set; }
    /// <summary>Gets or sets the affected artifact identifier.</summary>
    public string? ArtifactId { get; set; }
    /// <summary>Gets or sets the UTC observation time.</summary>
    public DateTime OccurredAtUtc { get; set; }
    /// <summary>Gets or sets the bounded outcome, without exception text or payloads.</summary>
    public string Result { get; set; } = string.Empty;
    /// <summary>Gets or sets the correlation GUID shared with optional identity audit.</summary>
    public Guid CorrelationId { get; set; }
}
