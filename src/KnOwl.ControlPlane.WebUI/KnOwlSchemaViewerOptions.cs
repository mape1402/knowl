namespace KnOwl.ControlPlane.WebUI;

/// <summary>Identifies exact read-only ButterMorph surfaces for a version.</summary>
public sealed record KnOwlSchemaViewerOptions(IReadOnlyList<(string Key, string Label, string Url)> Schemas);
