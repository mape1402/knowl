namespace KnOwl.Contracts.Authorization;

/// <summary>Describes a fixed action or a server-defined selector over a bound request's arguments.</summary>
public sealed class KnOwlOperationRequirement
{
    private readonly Func<IEnumerable<object?>, string?> _selector;
    private readonly Func<IEnumerable<object?>, string?>? _resourceSelector;
    private readonly Func<IEnumerable<object?>, string?>? _auditActionSelector;

    /// <summary>Initializes a fixed namespaced permission requirement.</summary>
    public KnOwlOperationRequirement(string permissionKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionKey);
        _selector = _ => permissionKey;
    }

    /// <summary>Initializes a server-owned selector for operations such as approve, reject and apply.</summary>
    public KnOwlOperationRequirement(Func<IEnumerable<object?>, string?> selector) =>
        _selector = selector ?? throw new ArgumentNullException(nameof(selector));

    /// <summary>Resolves the actual permission from the bound operation arguments.</summary>
    public string? Resolve(IEnumerable<object?> arguments) => _selector(arguments);

    private KnOwlOperationRequirement(Func<IEnumerable<object?>, string?> selector,
        Func<IEnumerable<object?>, string?>? resourceSelector, Func<IEnumerable<object?>, string?>? auditActionSelector = null)
    {
        _selector = selector;
        _resourceSelector = resourceSelector;
        _auditActionSelector = auditActionSelector;
    }

    /// <summary>Binds the permission to a resource selected by the server from authoritative route arguments.</summary>
    public KnOwlOperationRequirement WithResource(Func<IEnumerable<object?>, string?> resourceSelector)
        => new(_selector, resourceSelector ?? throw new ArgumentNullException(nameof(resourceSelector)), _auditActionSelector);

    /// <summary>Distinguishes a product action from an intentionally shared authorization capability.</summary>
    public KnOwlOperationRequirement WithAuditAction(Func<IEnumerable<object?>, string?> selector) =>
        new(_selector, _resourceSelector, selector ?? throw new ArgumentNullException(nameof(selector)));

    /// <summary>Resolves only a server-defined semantic action, without changing the permission evaluated by the guard.</summary>
    public string? ResolveAuditAction(IEnumerable<object?> arguments) => _auditActionSelector?.Invoke(arguments);

    /// <summary>Resolves the ownership root without accepting an actor, team or privilege from the request.</summary>
    public string? ResolveResource(IEnumerable<object?> arguments) => _resourceSelector?.Invoke(arguments);
}
