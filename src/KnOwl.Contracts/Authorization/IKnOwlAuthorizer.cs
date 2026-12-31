namespace KnOwl.Contracts.Authorization;

/// <summary>Authorizes a KnOwl action through the current host identity without requiring a WolfAuth implementation.</summary>
public interface IKnOwlAuthorizer
{
    /// <summary>Gets the authoritative decision for the current actor and requested server-defined operation.</summary>
    ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request,
        CancellationToken cancellationToken = default);
}
