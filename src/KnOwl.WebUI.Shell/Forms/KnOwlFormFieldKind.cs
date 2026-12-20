namespace KnOwl.WebUI.Shell.Forms;

/// <summary>Identifies the typed shared field used for an existing Razor model expression.</summary>
public enum KnOwlFormFieldKind
{
    /// <summary>Infers checkbox for a boolean model and text for other models.</summary>
    Auto,
    /// <summary>Uses a single-line field.</summary>
    Text,
    /// <summary>Uses a multiline field.</summary>
    TextArea,
    /// <summary>Preserves a hidden submitted value.</summary>
    Hidden,
    /// <summary>Uses a boolean checkbox with the MVC false-value companion.</summary>
    Checkbox,
    /// <summary>Uses a single-value choice field.</summary>
    Select,
    /// <summary>Uses a numeric field.</summary>
    Number
}
