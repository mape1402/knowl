using KnOwl.Contracts.Auditing;
using KnOwl.Auditing.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using KnOwl.Contracts.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KnOwl.Runtime.Api;

/// <summary>Enforces bound operation permissions before Runtime handlers can read or mutate state.</summary>
public sealed class KnOwlRuntimeAuthorizationFilter(IKnOwlAuthorizer? authorizer = null,
    ILogger<KnOwlRuntimeAuthorizationFilter>? logger = null) : IEndpointFilter
{
    private readonly KnOwlAuditBoundary? _audit;

    /// <summary>Preserves legacy construction while enabling host-scoped persistent operation audit.</summary>
    [ActivatorUtilitiesConstructor]
    public KnOwlRuntimeAuthorizationFilter(IEnumerable<KnOwlAuditBoundary> audits, IKnOwlAuthorizer? authorizer = null,
        ILogger<KnOwlRuntimeAuthorizationFilter>? logger = null) : this(authorizer, logger) => _audit = audits.SingleOrDefault();
    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var requirements = http.GetEndpoint()?.Metadata.GetOrderedMetadata<KnOwlOperationRequirement>() ?? [];
        var audit = new KnOwlHttpAuditScope(_audit, context, requirements, false);
        var guard = new KnOwlAuthorizationGuard(authorizer ?? new HostPolicyAuthorizer(http));
        var decision = await guard.CheckAsync(requirements, context.Arguments, http.RequestAborted);
        audit.Bind(decision);
        if (decision.IsAllowed) return await audit.InvokeAsync(next);
        await audit.DeniedAsync(decision);
        (logger ?? NullLogger<KnOwlRuntimeAuthorizationFilter>.Instance).LogWarning(
            "KnOwl authorization denied actor {ActorId}, permission {PermissionKey}, reason {Reason}, policy {PolicyVersion}.",
            decision.ActorId ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "unresolved",
            decision.PermissionKey, decision.Reason, decision.PolicyVersion);
        var unsupported = decision.Reason == "unsupported-action";
        return Results.Problem(title: unsupported ? "Unsupported action" : "Forbidden", statusCode: unsupported ? 400 : 403,
            extensions: new Dictionary<string, object?> { ["code"] = unsupported ? "unsupported-action" : "forbidden" });
    }

    private sealed class HostPolicyAuthorizer(HttpContext context) : IKnOwlAuthorizer
    {
        public ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var endpoint = context.GetEndpoint();
            // ASP.NET Core requires its authorization middleware before executing an endpoint carrying this metadata.
            var explicitlyAuthorized = endpoint?.Metadata.GetMetadata<IAllowAnonymous>() is null &&
                endpoint?.Metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0;
            return ValueTask.FromResult(new KnOwlAuthorizationDecision { IsAllowed = explicitlyAuthorized,
                Reason = explicitlyAuthorized ? "explicit-host-policy" : "authorization-not-configured",
                ActorId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, PolicyVersion = "host-policy" });
        }
    }
}
