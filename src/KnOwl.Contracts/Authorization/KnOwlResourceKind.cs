namespace KnOwl.Contracts.Authorization;

/// <summary>Identifies roots whose descendants inherit one resource ownership boundary.</summary>
public enum KnOwlResourceKind
{
    /// <summary>Owns an event definition and its versions.</summary>
    EventDefinition,
    /// <summary>Owns a command definition and its versions.</summary>
    CommandDefinition,
    /// <summary>Owns a schema type and its versions.</summary>
    SchemaType,
    /// <summary>Owns a metadata field and its versions.</summary>
    MetadataField,
    /// <summary>Owns a documentation space and its descendants.</summary>
    DocumentationSpace
}
