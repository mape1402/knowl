namespace KnOwl.Contracts.Authorization;

/// <summary>Creates stable host resource keys without accepting caller-supplied ownership or privileges.</summary>
public sealed class KnOwlResourceKeyFactory
{
    /// <summary>Creates a namespaced key for the authoritative root identifier, including nonexistent lookup identifiers.</summary>
    public string Create(KnOwlResourceKind kind, Guid rootId)
    {
        var segment = kind switch
        {
            KnOwlResourceKind.EventDefinition => "event",
            KnOwlResourceKind.CommandDefinition => "command",
            KnOwlResourceKind.SchemaType => "schema-type",
            KnOwlResourceKind.MetadataField => "metadata-field",
            KnOwlResourceKind.DocumentationSpace => "documentation-space",
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
        return $"knowl/{segment}/{rootId:N}";
    }
}
