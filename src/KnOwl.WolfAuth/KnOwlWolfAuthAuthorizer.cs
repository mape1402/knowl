using KnOwl.Contracts.Authorization;
using KnOwl.Contracts.Auditing;
using Microsoft.Extensions.DependencyInjection;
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
    private readonly KnOwlAuditContext? _auditContext;

    /// <summary>Shares the verified actor and correlation with optional product audit.</summary>
    [ActivatorUtilitiesConstructor]
    public KnOwlWolfAuthAuthorizer(KnOwlAuditContext auditContext, IWolfAuthEvaluator evaluator,
        IWolfAuthCurrentSubjectAccessor actors, IWolfAuthPermissionRegistry registry, WolfAuthOptions options,
        IWolfAuthAuditStore audit, IWolfAuthUnitOfWork unit, ILogger<KnOwlWolfAuthAuthorizer> logger)
        : this(evaluator, actors, registry, options, audit, unit, logger) => _auditContext = auditContext;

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
            if (actor is not null) _auditContext?.Initialize(actor.SubjectId.Value);
            if (actor is null) decision = Deny("unauthenticated", null, version);
            else if (string.IsNullOrWhiteSpace(version)) decision = Deny("policy-version-required", actor, version);
            else if (string.IsNullOrWhiteSpace(request.PermissionKey) ||
                !request.PermissionKey.StartsWith("knowl.", StringComparison.Ordinal) ||
                !_registry.TryGetPermission(new(request.PermissionKey), out _))
                decision = Deny("unknown-permission", actor, version);
            else
                decision = await EvaluateAsync(request, actor, version, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { decision = Deny("provider-error", actor, version); }

        if (!request.RecordAttempt && !decision.IsOverride) return decision;
        try
        {
            if (!decision.IsAllowed || decision.IsOverride)
            {
                await _audit.AppendAsync(new()
                {
                    Action = WolfAuthAuditAction.AuthorizationEvaluated, ActorSubjectId = actor?.SubjectId,
                    SubjectId = actor?.SubjectId, Succeeded = decision.IsAllowed,
                    Message = decision.IsOverride ? "KnOwl ownership override" : "KnOwl authorization denied",
                    Metadata = new Dictionary<string, string>
                    {
                        ["component"] = "KnOwl.authorization", ["correlationId"] = (_auditContext?.CorrelationId ?? Guid.NewGuid()).ToString("n"),
                        ["permissionKey"] = request.PermissionKey ?? "unrecognized", ["resourceKey"] = request.ResourceKey ?? "",
                        ["decisionReason"] = decision.Reason, ["policyVersion"] = version ?? "unavailable",
                        ["overrideReason"] = decision.IsOverride ? request.OverrideReason!.Trim() : ""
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

    private async ValueTask<KnOwlAuthorizationDecision> EvaluateAsync(KnOwlAuthorizationRequest request,
        WolfAuthSubject actor, string version, CancellationToken cancellationToken)
    {
        var explicitOverride = !string.IsNullOrWhiteSpace(request.OverrideReason);
        if (explicitOverride && string.IsNullOrWhiteSpace(request.ResourceKey)) return Deny("override-resource-required", actor, version);
        var permission = new WolfAuthPermissionKey(request.PermissionKey);
        WolfAuthResourceReference? resource = !explicitOverride && request.ResourceKey is not null
            ? new() { ResourceKey = request.ResourceKey } : null;
        var result = await _evaluator.CanAsync(WolfAuthEvaluationContext.ForPermission(actor, permission, resource: resource)
            with { PolicyVersion = version }, cancellationToken);
        if (!IsValid(result, permission, version)) return Deny("policy-error", actor, version);
        if (!result.IsAllowed) return Deny(result.Reason.ToString(), actor, version);
        if (!explicitOverride && result.Reason == WolfAuthEvaluationReason.AllowedByAdministratorOverride)
            return Deny("explicit-override-required", actor, version);
        if (explicitOverride)
        {
            var overridePermission = new WolfAuthPermissionKey("knowl.security.override");
            var overrideResult = await _evaluator.CanAsync(WolfAuthEvaluationContext.ForPermission(actor, overridePermission)
                with { PolicyVersion = version }, cancellationToken);
            if (!IsValid(overrideResult, overridePermission, version)) return Deny("policy-error", actor, version);
            if (!overrideResult.IsAllowed) return Deny("override-permission-denied", actor, version);
        }
        return new() { IsAllowed = true, Reason = explicitOverride ? "explicit-ownership-override" : result.Reason.ToString(),
            ActorId = actor.SubjectId.Value, PolicyVersion = version, IsOverride = explicitOverride };
    }

    private bool IsValid(WolfAuthEvaluationResult? result, WolfAuthPermissionKey permission, string version)
        => result is not null && Enum.IsDefined(result.Reason) && result.IsAllowed == ((int)result.Reason < 100) &&
            result.Reason != WolfAuthEvaluationReason.AllowedByDegradedCache &&
            (result.PolicyVersion is null || result.PolicyVersion == version) &&
            (!result.IsAllowed || result.PermissionKey == permission && result.ScopeKey == WolfAuthScopeKey.Global);

    private KnOwlAuthorizationDecision Deny(string reason, WolfAuthSubject? actor, string? version) =>
        new() { IsAllowed = false, Reason = reason, ActorId = actor?.SubjectId.Value, PolicyVersion = version };
}
