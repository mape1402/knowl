namespace KnOwl.Contracts.Authorization;

/// <summary>Exposes an authorization verdict and its trusted actor, reason and policy revision.</summary>
public sealed record KnOwlAuthorizationDecision
{
    /// <summary>Gets whether the operation is authorized.</summary>
    public required bool IsAllowed { get; init; }
    /// <summary>Gets the stable reason without provider exception or identity profile contents.</summary>
    public required string Reason { get; init; }
    /// <summary>Gets the host-resolved actor identifier when available.</summary>
    public string? ActorId { get; init; }
    /// <summary>Gets the authoritative policy revision.</summary>
    public string? PolicyVersion { get; init; }
    /// <summary>Gets the server-defined permission associated with this verdict.</summary>
    public string? PermissionKey { get; init; }
    /// <summary>Gets whether explicit administrative resource override authorized the operation.</summary>
    public bool IsOverride { get; init; }
}
