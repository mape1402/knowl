namespace KnOwl.Contracts.Authorization;

/// <summary>Describes a fixed action or a server-defined selector over a bound request's arguments.</summary>
public sealed class KnOwlOperationRequirement
{
    private readonly Func<IEnumerable<object?>, string?> _selector;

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
}
