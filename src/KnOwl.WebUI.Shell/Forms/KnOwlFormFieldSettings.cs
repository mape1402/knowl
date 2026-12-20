using Microsoft.AspNetCore.Mvc.Rendering;

namespace KnOwl.WebUI.Shell.Forms;

/// <summary>Supplies presentation overrides while model metadata and ModelState retain binding ownership.</summary>
public sealed record KnOwlFormFieldSettings
{
    /// <summary>Gets the requested field, or infers checkbox for a boolean model.</summary>
    public KnOwlFormFieldKind? Kind { get; init; }
    /// <summary>Gets an explicit DOM identifier required by an existing script.</summary>
    public string? Id { get; init; }
    /// <summary>Gets an optional display-label override.</summary>
    public string? Label { get; init; }
    /// <summary>Gets supporting field copy.</summary>
    public string? Description { get; init; }
    /// <summary>Gets the entry placeholder.</summary>
    public string? Placeholder { get; init; }
    /// <summary>Gets whether the field is immutable.</summary>
    public bool ReadOnly { get; init; }
    /// <summary>Gets whether the field is excluded from submission.</summary>
    public bool Disabled { get; init; }
    /// <summary>Gets the maximum accepted text length.</summary>
    public int? MaximumLength { get; init; }
    /// <summary>Gets the visible multiline row count.</summary>
    public int Rows { get; init; } = 4;
    /// <summary>Gets an existing numeric lower bound.</summary>
    public decimal? Minimum { get; init; }
    /// <summary>Gets an existing numeric upper bound.</summary>
    public decimal? Maximum { get; init; }
    /// <summary>Gets an existing numeric increment.</summary>
    public decimal? Step { get; init; }
    /// <summary>Gets existing server-provided selection options.</summary>
    public IEnumerable<SelectListItem> Choices { get; init; } = [];
}
