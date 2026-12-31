using KnOwl.Contracts.Auditing;
using KnOwl.Contracts.Authorization;
using Microsoft.AspNetCore.Http;

namespace KnOwl.Auditing.Http;

/// <summary>Observes an authorized HTTP boundary without copying request bodies, URLs or credentials.</summary>
internal sealed class KnOwlHttpAuditScope
{
    private readonly KnOwlAuditBoundary? _audit;
    private readonly EndpointFilterInvocationContext _invocation;
    private readonly IReadOnlyList<KnOwlOperationRequirement> _requirements;
    private IReadOnlyList<string>? _roots;

    internal KnOwlHttpAuditScope(KnOwlAuditBoundary? audit, EndpointFilterInvocationContext invocation,
        IReadOnlyList<KnOwlOperationRequirement> requirements, bool unresolvedPrivateReference = false)
    {
        _audit = audit; _invocation = invocation; _requirements = requirements;
        audit?.Prepare(invocation.HttpContext.Request.Headers["X-Correlation-ID"].ToString());
        if (unresolvedPrivateReference) _roots = [$"knowl/unresolved/{Guid.NewGuid():N}"];
    }

    internal void SetRoots(IReadOnlyList<string> roots) => _roots = roots;

    internal void Bind(KnOwlAuthorizationDecision decision) => _audit?.Bind(_invocation.HttpContext.User, decision.ActorId);

    internal Task DeniedAsync(KnOwlAuthorizationDecision decision) => RecordAsync("denied", decision.PermissionKey);

    internal async ValueTask<object?> InvokeAsync(EndpointFilterDelegate next)
    {
        var permission = Permission();
        using var operation = _audit?.Begin(permission);
        object? result;
        try
        {
            result = await next(_invocation);
        }
        catch (OperationCanceledException) when (_invocation.HttpContext.RequestAborted.IsCancellationRequested) { throw; }
        catch (Exception) { await RecordAsync("failed", permission); throw; }
        if (result is IStatusCodeHttpResult { StatusCode: >= 400 }) await RecordAsync("failed", permission);
        return result;
    }

    private string Permission(string? checkedPermission = null)
    {
        var requirement = _requirements.LastOrDefault();
        var permission = checkedPermission ?? requirement?.Resolve(_invocation.Arguments) ?? "knowl.portal.read";
        var action = requirement?.ResolveAuditAction(_invocation.Arguments);
        return action is null ? permission : permission[..(permission.LastIndexOf('.') + 1)] + action;
    }

    private async Task RecordAsync(string result, string? permission)
    {
        if (_audit is null) return;
        var roots = _roots ?? _requirements.Select(requirement => requirement.ResolveResource(_invocation.Arguments))
            .Where(root => root is not null).Cast<string>().Distinct().ToArray();
        var reference = _invocation.Arguments.OfType<Guid>().FirstOrDefault();
        var id = reference == Guid.Empty ? null : reference.ToString("N");
        foreach (var root in roots.Count > 0 ? roots.Cast<string?>() : [null])
            await _audit.RecordAsync(Permission(permission), root, id, result, _invocation.HttpContext.RequestAborted);
    }
}
