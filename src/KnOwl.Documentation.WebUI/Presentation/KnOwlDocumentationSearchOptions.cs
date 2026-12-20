namespace KnOwl.Documentation.WebUI.Presentation;

/// <summary>Preserves documentation search and route context when composing shared search controls.</summary>
public sealed record KnOwlDocumentationSearchOptions(string Id, string Label, string? Value, string Placeholder, string ClearUrl);
