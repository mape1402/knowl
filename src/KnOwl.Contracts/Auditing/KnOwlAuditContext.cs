using System.Security.Claims;

namespace KnOwl.Contracts.Auditing;

/// <summary>Retains one trusted host actor and correlation identity for an operation scope.</summary>
public sealed class KnOwlAuditContext
{
    private readonly AsyncLocal<Operation?> _operation = new();

    /// <summary>Gets the trusted actor, or the explicit system actor for background work.</summary>
    public string ActorId { get; private set; } = "system";

    /// <summary>Gets the correlation GUID shared with optional identity audit.</summary>
    public Guid CorrelationId { get; private set; } = Guid.NewGuid();

    /// <summary>Gets whether a host has supplied this scope's identity.</summary>
    public bool IsInitialized { get; private set; }

    /// <summary>Gets the explicit product action for the current asynchronous operation.</summary>
    public string? CurrentAction => _operation.Value?.Action;

    /// <summary>Gets the operation identity shared by mutations within the current operation.</summary>
    public Guid? CurrentOperationId => _operation.Value?.Id;

    /// <summary>Reuses a single valid EC-146 correlation header without accepting an actor or privilege header.</summary>
    public void PrepareCorrelation(string? suppliedCorrelation)
    {
        if (!Guid.TryParse(suppliedCorrelation, out var value) || value == Guid.Empty) return;
        if (IsInitialized && CorrelationId != value)
            throw new InvalidOperationException("An initialized audit scope cannot change correlation.");
        CorrelationId = value;
    }

    /// <summary>Uses a verified authorizer actor or the authenticated host principal, otherwise explicit anonymous.</summary>
    public void Initialize(ClaimsPrincipal principal, string? verifiedActorId = null)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (IsInitialized) return;
        var identity = principal.Identities.FirstOrDefault(candidate => candidate.IsAuthenticated);
        var actor = verifiedActorId ?? (identity is null ? null :
            identity.FindFirst("knowl:actor_id")?.Value ?? identity.FindFirst("oid")?.Value ??
            identity.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? identity.FindFirst("sub")?.Value ?? identity.Name);
        Initialize(string.IsNullOrWhiteSpace(actor) ? "anonymous" : actor);
    }

    /// <summary>Preserves the action across nested asynchronous persistence calls and restores it afterward.</summary>
    public IDisposable BeginOperation(string action)
    {
        if (!KnOwlAuditOperation.IsKnownAction(action)) throw new ArgumentException("Unknown product action.", nameof(action));
        var previous = _operation.Value;
        _operation.Value = new(action, previous?.Id ?? Guid.NewGuid());
        return new OperationScope(this, previous);
    }

    /// <summary>Binds a host principal once; callers must not populate it from request actor headers.</summary>
    public void Initialize(string actorId, Guid? correlationId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actorId);
        if (actorId.Length > 128 || actorId.Any(char.IsControl) || correlationId == Guid.Empty)
            throw new ArgumentException("Audit identity requires a bounded actor and a nonempty correlation GUID.");
        if (IsInitialized)
        {
            if (ActorId != actorId || (correlationId.HasValue && CorrelationId != correlationId))
                throw new InvalidOperationException("An initialized audit scope cannot change identity.");
            return;
        }
        ActorId = actorId;
        CorrelationId = correlationId ?? CorrelationId;
        IsInitialized = true;
    }

    private sealed record Operation(string Action, Guid Id);

    private sealed class OperationScope(KnOwlAuditContext context, Operation? previous) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            context._operation.Value = previous;
            _disposed = true;
        }
    }
}
