namespace KnOwl.ControlPlane.WebUI.Presentation;

/// <summary>Supplies existing server-side catalog search state to the shared presentation.</summary>
public sealed record KnOwlCatalogSearchOptions(string Id, string Label, string? Value,
    string Placeholder, string ClearUrl, int Count, int Total, IReadOnlyDictionary<string, string>? HiddenValues = null,
    bool ShowCount = true);
