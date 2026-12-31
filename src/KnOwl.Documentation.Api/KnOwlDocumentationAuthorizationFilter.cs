using KnOwl.Contracts.Auditing;
using KnOwl.Auditing.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Security.Claims;
using KnOwl.Contracts.Authorization;
using KnOwl.Documentation.Application;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KnOwl.Documentation.Api;

/// <summary>Enforces bound operation permissions before Documentation handlers can read or mutate state.</summary>
public sealed class KnOwlDocumentationAuthorizationFilter(IKnOwlAuthorizer? authorizer = null,
    ILogger<KnOwlDocumentationAuthorizationFilter>? logger = null) : IEndpointFilter
{
    private readonly KnOwlAuditBoundary? _audit;

    /// <summary>Preserves legacy construction while enabling host-scoped persistent operation audit.</summary>
    [ActivatorUtilitiesConstructor]
    public KnOwlDocumentationAuthorizationFilter(IEnumerable<KnOwlAuditBoundary> audits, IKnOwlAuthorizer? authorizer = null,
        ILogger<KnOwlDocumentationAuthorizationFilter>? logger = null) : this(authorizer, logger) => _audit = audits.SingleOrDefault();
    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var requirements = http.GetEndpoint()?.Metadata.GetOrderedMetadata<KnOwlOperationRequirement>() ?? [];
        var audit = new KnOwlHttpAuditScope(_audit, context, requirements, http.Request.RouteValues.ContainsKey("spaceKey") || http.Request.RouteValues.ContainsKey("pageId") || http.Request.RouteValues.ContainsKey("assetId"));
        var guard = new KnOwlAuthorizationGuard(authorizer ?? new HostPolicyAuthorizer(http));
        var decision = await guard.CheckAsync(requirements, context.Arguments, http.RequestAborted);
        if (decision.IsAllowed && requirements.Any(requirement =>
            requirement.Resolve(context.Arguments)?.StartsWith("knowl.documentation.", StringComparison.Ordinal) == true))
        {
            try
            {
                var docs = context.Arguments.OfType<IDocumentationInteractionService>().Single();
                var resolver = new DocumentationOwnershipResolver(docs);
                var route = http.Request.RouteValues;
                Guid? spaceId = null;
                var requiresRoot = false;
                if (route.TryGetValue("spaceKey", out var key))
                {
                    requiresRoot = true;
                    spaceId = await resolver.FromSpaceKeyAsync(key?.ToString() ?? "", http.RequestAborted);
                }
                else if (route.TryGetValue("pageId", out var page) && Guid.TryParse(page?.ToString(), out var pageId))
                {
                    requiresRoot = true;
                    spaceId = await resolver.FromPageAsync(pageId, http.RequestAborted);
                }
                else if (route.TryGetValue("assetId", out var asset) && Guid.TryParse(asset?.ToString(), out var assetId))
                {
                    requiresRoot = true;
                    spaceId = await resolver.FromAssetAsync(assetId, http.RequestAborted);
                }
                else if (context.Arguments.OfType<UpsertDocumentationSpaceRequest>().SingleOrDefault() is { } request)
                    spaceId = await resolver.FromSpaceKeyAsync(request.Key, http.RequestAborted);

                if (requiresRoot && spaceId is null) return Results.NotFound();
                if (spaceId is { } root)
                {
                    var resourceKey = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.DocumentationSpace, root);
                    audit.SetRoots([resourceKey]);
                    decision = await guard.CheckAsync(requirements.Select(requirement => requirement.WithResource(_ => resourceKey)),
                        context.Arguments, http.RequestAborted);
                }
            }
            catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested) { throw; }
            catch (Exception) { decision = new() { IsAllowed = false, Reason = "provider-error" }; }
        }
        audit.Bind(decision);
        if (decision.IsAllowed) return await audit.InvokeAsync(next);
        await audit.DeniedAsync(decision);
        (logger ?? NullLogger<KnOwlDocumentationAuthorizationFilter>.Instance).LogWarning(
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
            var explicitlyAuthorized = request.ResourceKey is null && endpoint?.Metadata.GetMetadata<IAllowAnonymous>() is null &&
                endpoint?.Metadata.GetOrderedMetadata<IAuthorizeData>().Count > 0;
            return ValueTask.FromResult(new KnOwlAuthorizationDecision { IsAllowed = explicitlyAuthorized,
                Reason = explicitlyAuthorized ? "explicit-host-policy" : "authorization-not-configured",
                ActorId = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value, PolicyVersion = "host-policy" });
        }
    }
}
