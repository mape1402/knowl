namespace KnOwl.Contracts.Authorization;

/// <summary>Identifies a server-defined action and optional canonical resource; it carries no caller-supplied privileges.</summary>
public sealed record KnOwlAuthorizationRequest
{
    /// <summary>Gets the namespaced permission required by the operation.</summary>
    public required string PermissionKey { get; init; }
    /// <summary>Gets the canonical resource identifier resolved by the host.</summary>
    public string? ResourceKey { get; init; }
    /// <summary>Gets a host-initiated ownership override reason; permission and durable audit are still mandatory.</summary>
    public string? OverrideReason { get; init; }
    /// <summary>Gets whether this is an actual operation attempt requiring durable audit rather than UI visibility.</summary>
    public bool RecordAttempt { get; init; } = true;
}
