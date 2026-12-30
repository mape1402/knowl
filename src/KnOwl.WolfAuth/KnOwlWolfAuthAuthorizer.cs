using KnOwl.Contracts.Authorization;
using Microsoft.Extensions.Logging;
using global::WolfAuth;
using global::WolfAuth.AspNetCore;

namespace KnOwl.WolfAuth;

/// <summary>Uses the same WolfAuth decision port in Local/Remote mode and persists denied KnOwl attempts.</summary>
public sealed class KnOwlWolfAuthAuthorizer : IKnOwlAuthorizer
{
    private readonly IWolfAuthEvaluator _evaluator;
    private readonly IWolfAuthCurrentSubjectAccessor _actors;
    private readonly IWolfAuthPermissionRegistry _registry;
    private readonly WolfAuthOptions _options;
    private readonly IWolfAuthAuditStore _audit;
    private readonly IWolfAuthUnitOfWork _unit;
    private readonly ILogger<KnOwlWolfAuthAuthorizer> _logger;

    /// <summary>Initializes host-owned authorization, identity, registry, audit and persistence dependencies.</summary>
    public KnOwlWolfAuthAuthorizer(IWolfAuthEvaluator evaluator, IWolfAuthCurrentSubjectAccessor actors,
        IWolfAuthPermissionRegistry registry, WolfAuthOptions options, IWolfAuthAuditStore audit,
        IWolfAuthUnitOfWork unit, ILogger<KnOwlWolfAuthAuthorizer> logger)
    {
        _evaluator = evaluator; _actors = actors; _registry = registry; _options = options;
        _audit = audit; _unit = unit; _logger = logger;
    }

    /// <inheritdoc />
    public async ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var version = _options.PolicyVersion;
        WolfAuthSubject? actor = null;
        KnOwlAuthorizationDecision decision;
        try
        {
            actor = await _actors.GetCurrentSubjectAsync(cancellationToken);
            if (actor is null) decision = Deny("unauthenticated", null, version);
            else if (string.IsNullOrWhiteSpace(version)) decision = Deny("policy-version-required", actor, version);
            else if (string.IsNullOrWhiteSpace(request.PermissionKey) ||
                !request.PermissionKey.StartsWith("knowl.", StringComparison.Ordinal) ||
                !_registry.TryGetPermission(new(request.PermissionKey), out _))
                decision = Deny("unknown-permission", actor, version);
            else
            {
                WolfAuthResourceReference? resource = request.ResourceKey is null ? null : new() { ResourceKey = request.ResourceKey };
                var permission = new WolfAuthPermissionKey(request.PermissionKey);
                var result = await _evaluator.CanAsync(WolfAuthEvaluationContext.ForPermission(actor, permission, resource: resource)
                    with { PolicyVersion = version }, cancellationToken);
                if (result is null || !Enum.IsDefined(result.Reason) || result.IsAllowed != ((int)result.Reason < 100) ||
                    result.Reason == WolfAuthEvaluationReason.AllowedByDegradedCache ||
                    result.PolicyVersion is not null && result.PolicyVersion != version ||
                    result.IsAllowed && (result.PermissionKey != permission || result.ScopeKey != WolfAuthScopeKey.Global))
                    decision = Deny("policy-error", actor, version);
                else decision = new() { IsAllowed = result.IsAllowed, Reason = result.Reason.ToString(),
                    ActorId = actor.SubjectId.Value, PolicyVersion = version,
                    IsOverride = result.IsAllowed && result.Reason == WolfAuthEvaluationReason.AllowedByAdministratorOverride };
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { decision = Deny("provider-error", actor, version); }

        if (!request.RecordAttempt) return decision;
        try
        {
            if (!decision.IsAllowed)
            {
                await _audit.AppendAsync(new()
                {
                    Action = WolfAuthAuditAction.AuthorizationEvaluated, ActorSubjectId = actor?.SubjectId,
                    SubjectId = actor?.SubjectId, Succeeded = false, Message = "KnOwl authorization denied",
                    Metadata = new Dictionary<string, string>
                    {
                        ["component"] = "KnOwl.authorization", ["correlationId"] = Guid.NewGuid().ToString("n"),
                        ["permissionKey"] = request.PermissionKey ?? "unrecognized", ["resourceKey"] = request.ResourceKey ?? "",
                        ["decisionReason"] = decision.Reason, ["policyVersion"] = version ?? "unavailable"
                    }
                }, cancellationToken);
            }
            await _unit.CommitAsync(cancellationToken);
            return decision;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            _logger.LogError("KnOwl authorization audit could not be committed.");
            return Deny("audit-unavailable", actor, version);
        }
    }

    private KnOwlAuthorizationDecision Deny(string reason, WolfAuthSubject? actor, string? version) =>
        new() { IsAllowed = false, Reason = reason, ActorId = actor?.SubjectId.Value, PolicyVersion = version };
}
