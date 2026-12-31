namespace KnOwl.WebUI.Shell;

/// <summary>Declares a server-owned permission on a KnOwl page or one of its handlers.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class KnOwlPagePermissionAttribute(string permissionKey) : Attribute
{
    /// <summary>Gets the canonical permission required by this page or handler.</summary>
    public string PermissionKey { get; } = permissionKey;

    /// <summary>Gets or sets whether the bound review action selects a more specific permission.</summary>
    public bool ReviewAction { get; set; }

    /// <summary>Gets or sets whether the bound lifecycle target selects a more specific permission.</summary>
    public bool LifecycleTransition { get; set; }
}
