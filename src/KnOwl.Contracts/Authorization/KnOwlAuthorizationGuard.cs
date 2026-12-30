namespace KnOwl.Contracts.Authorization;

/// <summary>Checks every server-defined operation requirement before invoking product behavior.</summary>
public sealed class KnOwlAuthorizationGuard(IKnOwlAuthorizer authorizer)
{
    /// <summary>Rejects direct host-adapter access before it can reach product data or mutate state.</summary>
    public async ValueTask RequireAsync(string permissionKey, CancellationToken cancellationToken = default)
    {
        var decision = await CheckAsync([new KnOwlOperationRequirement(permissionKey)], [], cancellationToken);
        if (!decision.IsAllowed) throw new KnOwlAuthorizationException();
    }

    /// <summary>Checks a canonical owning root before a direct adapter exposes or changes its content.</summary>
    public async ValueTask RequireResourceAsync(string permissionKey, KnOwlResourceKind kind, Guid rootId,
        CancellationToken cancellationToken = default)
    {
        if (rootId == Guid.Empty) throw new KnOwlAuthorizationException();
        var key = new KnOwlResourceKeyFactory().Create(kind, rootId);
        var decision = await CheckAsync([new KnOwlOperationRequirement(permissionKey).WithResource(_ => key)], [], cancellationToken);
        if (!decision.IsAllowed) throw new KnOwlAuthorizationException();
    }

    /// <summary>Returns the first denial and fails closed on missing metadata or provider failure.</summary>
    public async ValueTask<KnOwlAuthorizationDecision> CheckAsync(IEnumerable<KnOwlOperationRequirement> requirements,
        IEnumerable<object?> arguments, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var checkedAny = false;
        KnOwlAuthorizationDecision? last = null;
        try
        {
            foreach (var requirement in requirements)
            {
                checkedAny = true;
                var permission = requirement.Resolve(arguments);
                if (string.IsNullOrWhiteSpace(permission)) return new() { IsAllowed = false, Reason = "unsupported-action" };
                var result = await authorizer.AuthorizeAsync(new() { PermissionKey = permission,
                    ResourceKey = requirement.ResolveResource(arguments) }, cancellationToken);
                if (result is null || string.IsNullOrWhiteSpace(result.Reason))
                    return new() { IsAllowed = false, Reason = "provider-error", PermissionKey = permission };
                last = result with { PermissionKey = permission };
                if (!last.IsAllowed) return last;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return new() { IsAllowed = false, Reason = "provider-error" }; }
        return checkedAny && last is not null ? last : new() { IsAllowed = false, Reason = "authorization-not-configured" };
    }
}
