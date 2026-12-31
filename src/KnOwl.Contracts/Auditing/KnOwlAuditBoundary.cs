using System.Security.Claims;

namespace KnOwl.Contracts.Auditing;

/// <summary>Binds trusted request identity and records identifier-only failures outside a failed business context.</summary>
public sealed class KnOwlAuditBoundary(KnOwlAuditContext context, KnOwlOperationAuditWriter writer)
{
    /// <summary>Prepares the common correlation before optional identity authorization evaluates the operation.</summary>
    public void Prepare(string? correlation) => context.PrepareCorrelation(correlation);

    /// <summary>Uses a verified authorization actor or the authenticated host principal, never an actor header.</summary>
    public void Bind(ClaimsPrincipal principal, string? verifiedActor = null) => context.Initialize(principal, verifiedActor);

    /// <summary>Preserves a semantic lifecycle action across nested persistence calls.</summary>
    public IDisposable? Begin(string permission)
    {
        var action = Action(permission);
        return action is "edit" or "read" ? null : context.BeginOperation(action);
    }

    /// <summary>Persists a denied or failed attempt with a server-selected root, excluding payload and exception text.</summary>
    public Task RecordAsync(string permission, string? resourceKey, string? referenceId, string result,
        CancellationToken cancellationToken = default)
    {
        var parts = permission.Split('.');
        var type = parts.Length > 2 ? parts[1] : "operation";
        var id = referenceId ?? resourceKey?.Split('/').Last() ?? "global";
        if (id.Length > 128 || string.IsNullOrWhiteSpace(id) || id.Any(char.IsWhiteSpace) || id.Any(char.IsControl)) id = "unresolved";
        var read = type switch
        {
            "contracts" => "knowl.contracts.read", "ownership" or "security" => "knowl.security.read",
            "audit" => "knowl.audit.read", _ => $"knowl.{type}.read"
        };
        return writer.RecordAsync(new(Action(permission), type, id, read, resourceKey,
            type == "contract-versions" ? referenceId : null, type is "artifacts" or "runtime-artifacts" ? referenceId : null),
            result, cancellationToken);
    }

    private string Action(string permission) => permission.Split('.').Last() switch
    {
        "create" => "create", "submit" => "submit", "review" => "review", "approve" => "approve", "reject" => "reject",
        "abort" => "abort", "apply" => "apply", "promote" => "promote", "release" => "release", "execute" => "distribute",
        "distribute" => "distribute", "publish" => "publish", "transfer" => "ownership-transfer", "build" => "create",
        "write" or "edit" or "manage" => "edit", "export" => "export", _ => "read"
    };
}
