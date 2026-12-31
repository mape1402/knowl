using KnOwl.Contracts.Authorization;

namespace KnOwl.WebUI.Shell;

/// <summary>Binds a Razor page's reads and writes to the same ownership root used by its handler.</summary>
[AttributeUsage(AttributeTargets.Class, Inherited = true)]
public sealed class KnOwlPageResourceAttribute(KnOwlResourceKind kind) : Attribute
{
    /// <summary>Gets the canonical owning resource kind.</summary>
    public KnOwlResourceKind Kind { get; } = kind;

    /// <summary>Gets or sets the already-bound handler argument containing the root identifier.</summary>
    public string ParameterName { get; set; } = "id";

    /// <summary>Gets or sets the page property used by handlers whose root is form-bound.</summary>
    public string? BoundPropertyName { get; set; }

    /// <summary>Gets or sets whether a collection GET may omit a root and apply filtering inside its handler.</summary>
    public bool AllowUnboundRead { get; set; }
}
