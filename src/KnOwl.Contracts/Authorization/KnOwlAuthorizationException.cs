namespace KnOwl.Contracts.Authorization;

/// <summary>Signals a denied product operation without exposing identity-provider details.</summary>
public sealed class KnOwlAuthorizationException() : UnauthorizedAccessException("The requested KnOwl operation is forbidden.");
