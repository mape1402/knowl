namespace KnOwl.ControlPlane.WebUI;

/// <summary>
/// Configures one KnOwl Control Plane color palette.
/// </summary>
public sealed class KnOwlControlPlaneThemePaletteOptions
{
    /// <summary>Gets or sets the primary accent color.</summary>
    public string PrimaryColor { get; set; } = string.Empty;

    /// <summary>Gets or sets the primary accent hover color.</summary>
    public string PrimaryHoverColor { get; set; } = string.Empty;

    /// <summary>Gets or sets the sidebar background color.</summary>
    public string SidebarBackgroundColor { get; set; } = string.Empty;

    /// <summary>Gets or sets the sidebar brand background color.</summary>
    public string SidebarBrandBackgroundColor { get; set; } = string.Empty;

    /// <summary>Gets or sets the sidebar text color.</summary>
    public string SidebarTextColor { get; set; } = string.Empty;

    /// <summary>Gets or sets the sidebar muted text color.</summary>
    public string SidebarMutedTextColor { get; set; } = string.Empty;

    /// <summary>Gets or sets the main content background color.</summary>
    public string ContentBackgroundColor { get; set; } = string.Empty;

    /// <summary>Gets or sets the surface color used by top bars, cards, and forms.</summary>
    public string SurfaceColor { get; set; } = string.Empty;

    /// <summary>Gets or sets the main text color.</summary>
    public string TextColor { get; set; } = string.Empty;

    /// <summary>Gets or sets muted text color.</summary>
    public string MutedTextColor { get; set; } = string.Empty;

    /// <summary>Gets or sets border color.</summary>
    public string BorderColor { get; set; } = string.Empty;

    /// <summary>Gets or sets subtle background color.</summary>
    public string SubtleBackgroundColor { get; set; } = string.Empty;

    /// <summary>Gets or sets code background color.</summary>
    public string CodeBackgroundColor { get; set; } = string.Empty;

    /// <summary>Gets or sets code text color.</summary>
    public string CodeTextColor { get; set; } = string.Empty;

    /// <summary>Gets or sets shadow color.</summary>
    public string ShadowColor { get; set; } = string.Empty;
}
