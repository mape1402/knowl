namespace KnOwl.Contracts.Authorization;

/// <summary>Creates stable host resource keys without accepting caller-supplied ownership or privileges.</summary>
public sealed class KnOwlResourceKeyFactory
{
    /// <summary>Maps an event or command snapshot back to its owning definition root.</summary>
    public string Create(KnOwl.Contracts.Artifacts.ContractArtifactType kind, Guid definitionId) => Create(kind switch
    {
        KnOwl.Contracts.Artifacts.ContractArtifactType.Event => KnOwlResourceKind.EventDefinition,
        KnOwl.Contracts.Artifacts.ContractArtifactType.Command or KnOwl.Contracts.Artifacts.ContractArtifactType.CommandRequest
            or KnOwl.Contracts.Artifacts.ContractArtifactType.CommandReply => KnOwlResourceKind.CommandDefinition,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    }, definitionId);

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
