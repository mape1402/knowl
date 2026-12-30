namespace KnOwl.Contracts.Authorization;

/// <summary>Provides the fail-closed default when a host has not configured its authorization provider.</summary>
public sealed class KnOwlDenyAuthorizer : IKnOwlAuthorizer
{
    /// <inheritdoc />
    public ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(new KnOwlAuthorizationDecision { IsAllowed = false, Reason = "authorization-not-configured" });
    }
}
