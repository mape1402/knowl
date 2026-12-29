namespace KnOwl.Contracts.Registry;

/// <summary>Types of versioned inventory represented in the backend map.</summary>
public enum BackendMapNodeKind { BoundedContext, Service, Capability, Api, Consumer, Event, Command, Orchestration }

/// <summary>Declared relationships between backend inventory versions.</summary>
public enum BackendMapRelationKind { Contains, Provides, Exposes, Produces, Consumes, DependsOn, CallsChild }

/// <summary>Immutable identity of an exact inventory version.</summary>
public sealed record BackendMapNodeId(BackendMapNodeKind Kind, Guid Id);

/// <summary>An explicitly associated, exact documentation page version.</summary>
public sealed record BackendMapDocumentationReference(Guid SpaceId, Guid TopicId, Guid PageId, Guid VersionId, string Title, string VersionNumber);

/// <summary>A versioned node with explicit ownership.</summary>
public sealed record BackendMapNode(BackendMapNodeId Id, string Key, string VersionNumber, string OwnerTeam)
{
    /// <summary>Explicit contract definition identity when this node is an event or command version.</summary>
    public Guid? ContractDefinitionId { get; init; }
    /// <summary>Exact request contract for an API operation. Never inferred from response edges.</summary>
    public BackendMapNodeId? RequestContractId { get; init; }
    /// <summary>Storage identities, never serialized before documentation authorization.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<Guid> DocumentationVersionIds { get; init; } = [];
    /// <summary>Resolved references. A null entry denotes an unavailable target.</summary>
    public IReadOnlyList<BackendMapDocumentationReference?> Documentation { get; init; } = [];
}

/// <summary>A directed, explicitly typed relationship between two exact versions.</summary>
public sealed record BackendMapEdge(BackendMapNodeId From, BackendMapRelationKind Relation, BackendMapNodeId To);

/// <summary>A connected component of declared backend inventory relationships.</summary>
public sealed record BackendMapGraph(BackendMapNode Root, IReadOnlyList<BackendMapNode> Nodes, IReadOnlyList<BackendMapEdge> Edges);

/// <summary>Exact root lookup; service ownership is never inferred.</summary>
public sealed record BackendMapQuery(BackendMapNodeKind Kind, string Key, string VersionNumber, string OwnerTeam);

/// <summary>Query the backend map by exact service, event, command, API, capability or orchestration.</summary>
public interface IBackendMapGraph
{
    Task<BackendMapGraph?> Query(BackendMapQuery query, CancellationToken cancellationToken = default);
}

/// <summary>Associates an explicit inventory version with an exact documentation version.</summary>
public interface IBackendMapDocumentationRegistry
{
    Task Link(BackendMapQuery query, Guid versionId, CancellationToken cancellationToken = default);
}
