using System.Text.Json;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

/// <summary>Projects the persisted inventory into a graph without inferring missing identities or owners.</summary>
internal sealed class BackendMapGraphRepository(KnOwlDbContext db) : IBackendMapGraph
{
    public async Task<BackendMapGraph?> Query(BackendMapQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Kind is not (BackendMapNodeKind.Service or BackendMapNodeKind.Event or BackendMapNodeKind.Command or BackendMapNodeKind.Api or BackendMapNodeKind.Capability or BackendMapNodeKind.Orchestration) ||
            !Text(query.Key) || !Text(query.VersionNumber) || !Text(query.OwnerTeam))
            throw new ArgumentException("An exact supported kind, key, version and owner are required.");

        var contexts = await db.Set<BoundedContextVersion>().AsNoTracking().ToListAsync(cancellationToken);
        var services = await db.Set<ServiceVersion>().AsNoTracking().ToListAsync(cancellationToken);
        var capabilities = await db.Set<CapabilityVersion>().AsNoTracking().ToListAsync(cancellationToken);
        var orchestrations = await db.Set<BackendMapOrchestrationVersion>().AsNoTracking().ToListAsync(cancellationToken);
        var calls = await db.Set<BackendMapOrchestrationCall>().AsNoTracking().ToListAsync(cancellationToken);
        var providers = await db.Set<CapabilityProvider>().AsNoTracking().ToListAsync(cancellationToken);
        var operations = await db.Set<ApiOperationVersion>().AsNoTracking().ToListAsync(cancellationToken);
        var messaging = await db.Set<MessagingEndpointVersion>().AsNoTracking().ToListAsync(cancellationToken);
        var events = await db.EventVersions.AsNoTracking().Include(x => x.EventDefinition).ToListAsync(cancellationToken);
        var commands = await db.CommandVersions.AsNoTracking().Include(x => x.CommandDefinition).ToListAsync(cancellationToken);
        var ownership = await db.Set<ContractOwnerAssignment>().AsNoTracking().ToListAsync(cancellationToken);
        var flows = await db.Set<ContractFlowParticipant>().AsNoTracking().ToListAsync(cancellationToken);
        var dependencies = await db.Set<InventoryDependency>().AsNoTracking().ToListAsync(cancellationToken);
        var documentation = await db.Set<BackendMapDocumentationLink>().AsNoTracking().ToListAsync(cancellationToken);

        // An unregistered legacy reference has no authoritative owner or graph identity.
        if (query.Kind == BackendMapNodeKind.Orchestration && !orchestrations.Any(x => x.Key == query.Key && x.VersionNumber == query.VersionNumber) &&
            flows.Any(x => x.Role == "OrchestrationConsumer" &&
                x.OrchestrationKey == query.Key && x.OrchestrationVersion == query.VersionNumber))
            throw new InvalidOperationException("The orchestration reference has no registered identity or owner.");

        var nodes = new List<BackendMapNode>();
        var edges = new List<BackendMapEdge>();
        var broken = new HashSet<BackendMapNodeId>();
        var ids = new HashSet<BackendMapNodeId>();
        BackendMapNodeId Id(BackendMapNodeKind kind, Guid id) => new(kind, id);
        void Add(BackendMapNodeKind kind, Guid id, string key, string version, string owner, Guid? definitionId = null)
        {
            var node = new BackendMapNode(Id(kind, id), key, version, owner) { ContractDefinitionId = definitionId };
            nodes.Add(node); ids.Add(node.Id);
        }
        void Link(BackendMapNodeId from, BackendMapRelationKind relation, BackendMapNodeId to)
        {
            if (ids.Contains(from) && ids.Contains(to)) edges.Add(new(from, relation, to));
            else { if (ids.Contains(from)) broken.Add(from); if (ids.Contains(to)) broken.Add(to); }
        }

        foreach (var c in contexts) Add(BackendMapNodeKind.BoundedContext, c.Id, c.Key, c.VersionNumber, c.OwnerTeam);
        foreach (var s in services) Add(BackendMapNodeKind.Service, s.Id, s.Key, s.VersionNumber, s.OwnerTeam);
        foreach (var c in capabilities) Add(BackendMapNodeKind.Capability, c.Id, c.Key, c.VersionNumber, c.OwnerTeam);
        foreach (var o in orchestrations) Add(BackendMapNodeKind.Orchestration, o.Id, o.Key, o.VersionNumber, o.OwnerTeam);
        foreach (var o in operations)
        {
            var owner = services.SingleOrDefault(s => s.Id == o.ServiceId);
            if (owner is not null) Add(BackendMapNodeKind.Api, o.Id, o.Key, o.VersionNumber, owner.OwnerTeam);
            else if (query.Kind == BackendMapNodeKind.Api && o.Key == query.Key && o.VersionNumber == query.VersionNumber)
                throw new InvalidOperationException("The API operation has no registered owner.");
        }
        foreach (var m in messaging.Where(m => m.Role == "consumer"))
        {
            var owner = services.SingleOrDefault(s => s.Id == m.ServiceId);
            if (owner is not null) Add(BackendMapNodeKind.Consumer, m.Id, m.Key, m.VersionNumber, owner.OwnerTeam);
        }

        string? ContractOwner(ContractArtifactType type, Guid id)
        {
            var matches = ownership.Where(x => x.ContractType == type && x.ContractVersionId == id).Take(2).ToArray();
            if (matches.Length > 1) throw new InvalidOperationException("Contract ownership is ambiguous.");
            if (matches.Length == 0) return null;
            var assignment = matches[0];
            var context = contexts.SingleOrDefault(x => x.Id == assignment.BoundedContextId);
            if (context is null) return null;
            if (assignment.ServiceId is null) return context.OwnerTeam;
            return services.SingleOrDefault(x => x.Id == assignment.ServiceId && x.BoundedContextId == context.Id)?.OwnerTeam;
        }
        foreach (var e in events)
        {
            var owner = ContractOwner(ContractArtifactType.Event, e.Id);
            if (owner is not null) Add(BackendMapNodeKind.Event, e.Id, e.EventDefinition.Key, e.VersionNumber, owner, e.EventDefinitionId);
            else if (query.Kind == BackendMapNodeKind.Event && e.EventDefinition.Key == query.Key && e.VersionNumber == query.VersionNumber)
                throw new InvalidOperationException("The event version has no unambiguous registered owner.");
        }
        foreach (var c in commands)
        {
            var owner = ContractOwner(ContractArtifactType.Command, c.Id);
            if (owner is not null) Add(BackendMapNodeKind.Command, c.Id, c.CommandDefinition.Key, c.VersionNumber, owner, c.CommandDefinitionId);
            else if (query.Kind == BackendMapNodeKind.Command && c.CommandDefinition.Key == query.Key && c.VersionNumber == query.VersionNumber)
                throw new InvalidOperationException("The command version has no unambiguous registered owner.");
        }

        BackendMapNodeId ContractId(ContractArtifactType type, Guid id) => Id(type switch
        {
            ContractArtifactType.Event => BackendMapNodeKind.Event,
            ContractArtifactType.Command => BackendMapNodeKind.Command,
            _ => throw new InvalidOperationException("Unknown contract type in the registry.")
        }, id);
        foreach (var s in services) Link(Id(BackendMapNodeKind.BoundedContext, s.BoundedContextId), BackendMapRelationKind.Contains, Id(BackendMapNodeKind.Service, s.Id));
        foreach (var p in providers) Link(Id(BackendMapNodeKind.Service, p.ServiceId), BackendMapRelationKind.Provides, Id(BackendMapNodeKind.Capability, p.CapabilityId));
        foreach (var call in calls) Link(Id(BackendMapNodeKind.Orchestration, call.ParentId), BackendMapRelationKind.CallsChild, Id(BackendMapNodeKind.Orchestration, call.ChildId));
        foreach (var o in operations) Link(Id(BackendMapNodeKind.Service, o.ServiceId), BackendMapRelationKind.Exposes, Id(BackendMapNodeKind.Api, o.Id));
        foreach (var a in ownership)
        {
            var owner = a.ServiceId is { } s ? Id(BackendMapNodeKind.Service, s) : Id(BackendMapNodeKind.BoundedContext, a.BoundedContextId);
            Link(owner, BackendMapRelationKind.Contains, ContractId(a.ContractType, a.ContractVersionId));
        }
        foreach (var m in messaging)
        {
            var service = Id(BackendMapNodeKind.Service, m.ServiceId);
            var contract = ContractId(m.ContractType, m.ContractVersionId);
            if (m.Role == "consumer")
            {
                var consumer = Id(BackendMapNodeKind.Consumer, m.Id);
                Link(service, BackendMapRelationKind.Contains, consumer);
                Link(consumer, BackendMapRelationKind.Consumes, contract);
            }
            else if (m.Role == "producer") Link(service, BackendMapRelationKind.Produces, contract);
            else if (ids.Contains(service)) broken.Add(service);
        }
        foreach (var f in flows)
        {
            var contract = ContractId(f.ContractType, f.ContractVersionId);
            if (f.Role == "OrchestrationConsumer")
            {
                var matches = orchestrations.Where(o => o.Key == f.OrchestrationKey && o.VersionNumber == f.OrchestrationVersion).Take(2).ToArray();
                if (matches.Length != 1) { if (ids.Contains(contract)) broken.Add(contract); }
                else Link(Id(BackendMapNodeKind.Orchestration, matches[0].Id), BackendMapRelationKind.Consumes, contract);
            }
            else if (f.ServiceId is { } serviceId)
                Link(Id(BackendMapNodeKind.Service, serviceId), f.Role == "Producer" ? BackendMapRelationKind.Produces : BackendMapRelationKind.Consumes, contract);
            else if (ids.Contains(contract)) broken.Add(contract);
        }

        BackendMapNodeId? ResolveReference(string? json)
        {
            if (json is null) return null;
            var reference = JsonSerializer.Deserialize<ApiOperationContract>(json) ?? throw new InvalidOperationException("An API contract reference is invalid.");
            var kind = reference.Type.ToLowerInvariant() switch { "event" => BackendMapNodeKind.Event, "command" => BackendMapNodeKind.Command, _ => (BackendMapNodeKind?)null };
            if (kind is null) throw new InvalidOperationException("An API contract reference has an unknown type.");
            var matches = nodes.Where(n => n.Id.Kind == kind && n.Key == reference.Key && n.VersionNumber == reference.VersionNumber).Take(2).ToArray();
            if (matches.Length > 1) throw new InvalidOperationException("An API contract reference is ambiguous.");
            return matches.Length == 1 ? matches[0].Id : null;
        }
        var requests = new Dictionary<BackendMapNodeId, BackendMapNodeId>();
        foreach (var o in operations)
        {
            var api = Id(BackendMapNodeKind.Api, o.Id);
            foreach (var (json, isRequest) in new[] { (o.RequestContractJson, true), (o.ResponseContractJson, false) })
            {
                if (json is null) continue;
                var contract = ResolveReference(json);
                if (contract is null) { if (ids.Contains(api)) broken.Add(api); }
                else
                {
                    Link(api, BackendMapRelationKind.DependsOn, contract);
                    if (isRequest) requests.Add(api, contract);
                }
            }
        }
        BackendMapNodeKind? Kind(string kind) => kind switch
        {
            "service" => BackendMapNodeKind.Service, "api" => BackendMapNodeKind.Api, "consumer" => BackendMapNodeKind.Consumer,
            "event" => BackendMapNodeKind.Event, "command" => BackendMapNodeKind.Command, _ => null
        };
        foreach (var d in dependencies)
        {
            var source = Kind(d.DependentKind); var target = Kind(d.TargetKind);
            if (source is null || target is null) throw new InvalidOperationException("An inventory dependency has an unknown kind.");
            Link(Id(source.Value, d.DependentId), BackendMapRelationKind.DependsOn, Id(target.Value, d.TargetId));
        }

        var byNode = documentation.ToLookup(x => new BackendMapNodeId(x.NodeKind, x.NodeId), x => x.VersionId);
        nodes = nodes.Select(node => node with
        {
            RequestContractId = requests.GetValueOrDefault(node.Id),
            DocumentationVersionIds = byNode[node.Id].OrderBy(id => id).ToArray()
        }).ToList();
        var graph = BackendMapGraphCalculator.Query(query, nodes, edges);
        if (graph is not null && graph.Nodes.Any(n => broken.Contains(n.Id)))
            throw new InvalidOperationException("A related inventory version or orchestration has no unambiguous identity and owner.");
        return graph;
    }

    private static bool Text(string? value) => !string.IsNullOrWhiteSpace(value) && value == value.Trim();
}
