namespace KnOwl.Contracts.Authorization;

/// <summary>Allows explicitly configured development/test hosts and rejects production composition.</summary>
public sealed class KnOwlDevelopmentAuthorizer : IKnOwlAuthorizer
{
    /// <summary>Initializes explicit permissive mode using the actual environment name supplied by the host.</summary>
    public KnOwlDevelopmentAuthorizer(string environmentName)
    {
        if (environmentName is not ("Development" or "Testing" or "Test"))
            throw new InvalidOperationException("Permissive KnOwl authorization requires an explicit development or test environment.");
    }

    /// <inheritdoc />
    public ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(new KnOwlAuthorizationDecision { IsAllowed = true,
            Reason = "explicit-development-mode", ActorId = "development", PolicyVersion = "development" });
    }
}
