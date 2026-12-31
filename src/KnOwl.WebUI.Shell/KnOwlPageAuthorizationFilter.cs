using System.Reflection;
using KnOwl.Contracts.Auditing;
using KnOwl.Contracts.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.WebUI.Shell;

/// <summary>Checks KnOwl Razor handlers before they can read data or mutate application state.</summary>
public sealed class KnOwlPageAuthorizationFilter(IKnOwlAuthorizer? authorizer = null) : IAsyncPageFilter
{
    private readonly KnOwlAuditBoundary? _audit;

    /// <summary>Uses the shared trusted audit boundary while preserving legacy filter construction.</summary>
    [ActivatorUtilitiesConstructor]
    public KnOwlPageAuthorizationFilter(IEnumerable<KnOwlAuditBoundary> audits, IKnOwlAuthorizer? authorizer = null)
        : this(authorizer) => _audit = audits.SingleOrDefault();

    /// <inheritdoc />
    public Task OnPageHandlerSelectionAsync(PageHandlerSelectedContext context) => Task.CompletedTask;

    /// <inheritdoc />
    public async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        var type = context.HandlerInstance.GetType();
        var pagePermissions = type.GetCustomAttributes<KnOwlPagePermissionAttribute>(true).ToArray();
        var ownsPage = type.Assembly.GetName().Name is "KnOwl.ControlPlane.WebUI" or "KnOwl.Runtime.WebUI" or "KnOwl.Documentation.WebUI";
        if (!ownsPage && pagePermissions.Length == 0) { await next(); return; }
        var handlerPermissions = context.HandlerMethod?.MethodInfo.GetCustomAttributes<KnOwlPagePermissionAttribute>(true).ToArray() ?? [];
        if (pagePermissions.Length == 0 && context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
        { await next(); return; }
        var isRead = HttpMethods.IsGet(context.HttpContext.Request.Method) || HttpMethods.IsHead(context.HttpContext.Request.Method);
        _audit?.Prepare(context.HttpContext.Request.Headers["X-Correlation-ID"].ToString());
        // A write handler must declare its own action; inheriting a page's read permission is insufficient.
        if (pagePermissions.Length == 0 || !isRead && handlerPermissions.Length == 0)
        { await DenyAsync(context, "knowl.portal.read", null); return; }

        var ownership = type.GetCustomAttribute<KnOwlPageResourceAttribute>(true);
        string? resourceKey = null;
        if (ownership is not null)
        {
            var value = context.HandlerArguments.TryGetValue(ownership.ParameterName, out var argument) ? argument :
                ownership.BoundPropertyName is { } name ? type.GetProperty(name)?.GetValue(context.HandlerInstance) : null;
            if (value is Guid id && id != Guid.Empty)
                resourceKey = new KnOwlResourceKeyFactory().Create(ownership.Kind, id);
            else if (!isRead || !ownership.AllowUnboundRead)
            { await DenyAsync(context, pagePermissions[0].PermissionKey, $"knowl/unresolved/{Guid.NewGuid():N}"); return; }
        }
        var requirements = pagePermissions.Concat(handlerPermissions).Select(permission =>
            new KnOwlOperationRequirement(permission.ReviewAction ? ReviewPermission(context.HandlerArguments) :
                permission.LifecycleTransition ? TransitionPermission(context.HandlerArguments) : permission.PermissionKey)
                .WithResource(_ => resourceKey)).ToArray();
        var effectiveAuthorizer = authorizer ?? new ExplicitHostAuthorizer(context);
        var decision = await new KnOwlAuthorizationGuard(effectiveAuthorizer)
            .CheckAsync(requirements, context.HandlerArguments.Values, context.HttpContext.RequestAborted);
        _audit?.Bind(context.HttpContext.User, decision.ActorId);
        if (!decision.IsAllowed) { await DenyAsync(context, decision.PermissionKey ?? "knowl.portal.read", resourceKey); return; }
        var permission = AuditPermission(context, requirements.Last().Resolve(context.HandlerArguments.Values) ?? "knowl.portal.read");
        using var operation = _audit?.Begin(permission);
        PageHandlerExecutedContext executed;
        try
        {
            executed = await next();
        }
        catch (OperationCanceledException) when (context.HttpContext.RequestAborted.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            if (_audit is not null) await _audit.RecordAsync(permission, resourceKey, null, "failed", context.HttpContext.RequestAborted);
            throw;
        }
        if (executed.Exception is not null && !executed.ExceptionHandled && _audit is not null)
            await _audit.RecordAsync(permission, resourceKey, null, "failed", context.HttpContext.RequestAborted);
    }

    private async Task DenyAsync(PageHandlerExecutingContext context, string permission, string? resource)
    {
        _audit?.Bind(context.HttpContext.User);
        if (_audit is not null) await _audit.RecordAsync(AuditPermission(context, permission), resource, null, "denied", context.HttpContext.RequestAborted);
        context.Result = Denied();
    }

    private string AuditPermission(PageHandlerExecutingContext context, string permission)
    {
        var review = context.HandlerMethod?.MethodInfo.GetCustomAttributes<KnOwlPagePermissionAttribute>(true).Any(attribute => attribute.ReviewAction) == true;
        return review && context.HandlerArguments.TryGetValue("action", out var action) && action?.ToString() == "abort"
            ? "knowl.contract-versions.abort" : permission;
    }

    private static string ReviewPermission(IDictionary<string, object?> arguments)
        => arguments.TryGetValue("action", out var action) ? action?.ToString()?.Trim().ToLowerInvariant() switch
        {
            "approve" => "knowl.contract-versions.approve",
            "reject" => "knowl.contract-versions.reject",
            "apply" => "knowl.contract-versions.apply",
            "abort" => "knowl.contract-versions.submit",
            _ => "knowl.contract-versions.review"
        } : "knowl.contract-versions.review";

    private static ObjectResult Denied() => new(new ProblemDetails { Title = "Forbidden", Status = 403 }) { StatusCode = 403 };

    private static string TransitionPermission(IDictionary<string, object?> arguments)
        => arguments.TryGetValue("targetStatus", out var target) ? target?.ToString() switch
        {
            "Draft" => "knowl.contract-versions.reject",
            "InReview" => "knowl.contract-versions.submit",
            "Abandoned" => "knowl.contract-versions.edit",
            "Approved" => "knowl.contract-versions.approve",
            "Deployed" => "knowl.contract-versions.distribute",
            "Deprecated" or "Archived" => "knowl.contract-versions.promote",
            _ => "knowl.contract-versions.promote"
        } : "knowl.contract-versions.promote";

    private sealed class ExplicitHostAuthorizer(PageHandlerExecutingContext context) : IKnOwlAuthorizer
    {
        public ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var configured = request.ResourceKey is null && context.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>().Any();
            return ValueTask.FromResult(new KnOwlAuthorizationDecision { IsAllowed = configured,
                Reason = configured ? "explicit-host-policy" : "authorization-not-configured", PolicyVersion = "host-policy" });
        }
    }
}
