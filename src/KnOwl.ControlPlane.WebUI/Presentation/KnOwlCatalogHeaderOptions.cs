namespace KnOwl.ControlPlane.WebUI.Presentation;

/// <summary>Supplies catalog copy and the existing navigation or designer action to a common header.</summary>
public sealed record KnOwlCatalogHeaderOptions(string Title, string Description, string ActionText,
    string ActionUrl, bool OpensDesigner = false, string? DesignerTitle = null,
    string? DesignerRedirectUrl = null, bool CreatesEvent = false, string? CreatePermission = null);
