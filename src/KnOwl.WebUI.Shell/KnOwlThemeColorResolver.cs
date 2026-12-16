using System.Text.RegularExpressions;

namespace KnOwl.WebUI.Shell;

/// <summary>Validates host palette values and derives readable shared accent foregrounds.</summary>
public sealed partial class KnOwlThemeColorResolver
{
    /// <summary>Preserves a valid host hex color and otherwise uses the documented default.</summary>
    public string Resolve(string? value, string fallback)
        => value is not null && HexColor().IsMatch(value.Trim()) ? value.Trim() : fallback;

    /// <summary>Preserves a single CSS color expression without allowing additional declarations or markup.</summary>
    public string ResolveRaw(string? value, string fallback)
        => string.IsNullOrWhiteSpace(value) || value.IndexOfAny([';', '{', '}', '<', '>', '\r', '\n']) >= 0 ? fallback : value.Trim();

    /// <summary>Chooses a contrasting foreground for a validated host accent.</summary>
    public string Foreground(string color)
    {
        var hex = color.TrimStart('#');
        if (hex.Length == 3) hex = string.Concat(hex.Select(character => $"{character}{character}"));
        var red = Convert.ToInt32(hex[..2], 16);
        var green = Convert.ToInt32(hex.Substring(2, 2), 16);
        var blue = Convert.ToInt32(hex.Substring(4, 2), 16);
        return (red * 299 + green * 587 + blue * 114) / 1000 >= 150 ? "#04100b" : "#ffffff";
    }

    [GeneratedRegex("^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")]
    private static partial Regex HexColor();
}
