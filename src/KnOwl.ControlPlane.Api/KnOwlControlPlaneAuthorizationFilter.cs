using System.Security.Claims;
using KnOwl.Contracts.Authorization;
using KnOwl.ControlPlane.Application;
using KnOwl.Contracts.Artifacts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace KnOwl.ControlPlane.Api;

/// <summary>Enforces bound operation permissions before Control Plane handlers can read or mutate state.</summary>
public sealed class KnOwlControlPlaneAuthorizationFilter(IKnOwlAuthorizer? authorizer = null,
    ILogger<KnOwlControlPlaneAuthorizationFilter>? logger = null, IContractReviewService? reviews = null,
    IEventInteractionService? events = null, ICommandInteractionService? commands = null) : IEndpointFilter
{
    /// <inheritdoc />
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var requirements = http.GetEndpoint()?.Metadata.GetOrderedMetadata<KnOwlOperationRequirement>() ?? [];
        var guard = new KnOwlAuthorizationGuard(authorizer ?? new HostPolicyAuthorizer(http));
        var decision = await guard.CheckAsync(requirements, context.Arguments, http.RequestAborted);
        if (decision.IsAllowed && http.GetEndpoint()?.Metadata.GetMetadata<KnOwlOwnedReferenceRequirement>() is { } reference)
        {
            try
            {
                if (!http.Request.RouteValues.TryGetValue(reference.ParameterName, out var value) ||
                    !Guid.TryParse(value?.ToString(), out var id)) return Results.NotFound();
                var resourceKey = await ResolveReferenceAsync(reference.Kind, id, http.RequestAborted);
                if (resourceKey is null) return Results.NotFound();
                decision = await guard.CheckAsync(requirements.Select(requirement => requirement.WithResource(_ => resourceKey)),
                    context.Arguments, http.RequestAborted);
            }
            catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested) { throw; }
            catch (Exception) { decision = new() { IsAllowed = false, Reason = "provider-error" }; }
        }
        if (decision.IsAllowed) return await next(context);
        (logger ?? NullLogger<KnOwlControlPlaneAuthorizationFilter>.Instance).LogWarning(
            "KnOwl authorization denied actor {ActorId}, permission {PermissionKey}, reason {Reason}, policy {PolicyVersion}.",
            decision.ActorId ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "unresolved",
            decision.PermissionKey, decision.Reason, decision.PolicyVersion);
        var unsupported = decision.Reason == "unsupported-action";
        return Results.Problem(title: unsupported ? "Unsupported action" : "Forbidden", statusCode: unsupported ? 400 : 403,
            extensions: new Dictionary<string, object?> { ["code"] = unsupported ? "unsupported-action" : "forbidden" });
    }

    private async ValueTask<string?> ResolveReferenceAsync(KnOwlOwnedReferenceKind kind, Guid id, CancellationToken cancellationToken)
    {
        var keys = new KnOwlResourceKeyFactory();
        switch (kind)
        {
            case KnOwlOwnedReferenceKind.Review:
                var review = await (reviews ?? throw new InvalidOperationException("Review source is not configured.")).Get(id, cancellationToken);
                return review is null ? null : keys.Create(review.Kind, review.DefinitionId);
            case KnOwlOwnedReferenceKind.EventVersion:
                var eventVersion = await (events ?? throw new InvalidOperationException("Event source is not configured.")).GetVersionById(id, cancellationToken);
                return eventVersion is null ? null : keys.Create(ContractArtifactType.Event, eventVersion.EventDefinitionId);
            case KnOwlOwnedReferenceKind.CommandVersion:
                var commandVersion = await (commands ?? throw new InvalidOperationException("Command source is not configured.")).GetVersionById(id, cancellationToken);
                return commandVersion is null ? null : keys.Create(ContractArtifactType.Command, commandVersion.CommandDefinitionId);
            default: throw new InvalidOperationException("Unsupported ownership reference.");
        }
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
