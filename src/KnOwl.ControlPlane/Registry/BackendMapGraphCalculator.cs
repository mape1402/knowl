using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Builds a connected graph solely from explicitly declared inventory relationships.</summary>
public static class BackendMapGraphCalculator
{
    public static BackendMapGraph? Query(BackendMapQuery query, IEnumerable<BackendMapNode> nodes, IEnumerable<BackendMapEdge> edges)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(edges);
        if (query.Kind is not (BackendMapNodeKind.Service or BackendMapNodeKind.Event or BackendMapNodeKind.Command or BackendMapNodeKind.Api or BackendMapNodeKind.Capability or BackendMapNodeKind.Orchestration) ||
            !ValidText(query.Key) || !ValidText(query.VersionNumber) || !ValidText(query.OwnerTeam))
            throw new ArgumentException("An exact supported kind, key, version and owner are required.");

        var index = new Dictionary<BackendMapNodeId, BackendMapNode>();
        foreach (var node in nodes)
        {
            ArgumentNullException.ThrowIfNull(node);
            if (node.Id is null || node.Id.Id == Guid.Empty || !Enum.IsDefined(node.Id.Kind) ||
                !ValidText(node.Key) || !ValidText(node.VersionNumber) || !ValidText(node.OwnerTeam))
                throw new ArgumentException("Every node needs an explicit identity, kind, key, version and owner.");
            if (!index.TryAdd(node.Id, node)) throw new InvalidOperationException("A graph identity is duplicated.");
        }

        var links = edges.ToArray();
        foreach (var edge in links)
        {
            if (edge is null || edge.From is null || edge.To is null || !Enum.IsDefined(edge.Relation))
                throw new ArgumentException("Every edge needs an explicit type and endpoints.");
            if (!index.ContainsKey(edge.From) || !index.ContainsKey(edge.To))
                throw new InvalidOperationException("A graph relationship refers to an unknown version.");
        }

        var matches = index.Values.Where(n => n.Id.Kind == query.Kind && n.Key == query.Key &&
            n.VersionNumber == query.VersionNumber && n.OwnerTeam == query.OwnerTeam).Take(2).ToArray();
        if (matches.Length == 0) return null;
        if (matches.Length > 1) throw new InvalidOperationException("The requested version and owner are ambiguous.");

        var found = new HashSet<BackendMapNodeId> { matches[0].Id };
        var queue = new Queue<BackendMapNodeId>();
        queue.Enqueue(matches[0].Id);
        while (queue.TryDequeue(out var current))
            foreach (var edge in links.Where(x => x.From == current || x.To == current))
            {
                var other = edge.From == current ? edge.To : edge.From;
                if (found.Add(other)) queue.Enqueue(other);
            }

        return new(matches[0], index.Values.Where(x => found.Contains(x.Id)).OrderBy(x => x.Id.Kind).ThenBy(x => x.Key, StringComparer.Ordinal)
            .ThenBy(x => x.VersionNumber, StringComparer.Ordinal).ThenBy(x => x.Id.Id).ToArray(),
            links.Where(x => found.Contains(x.From) && found.Contains(x.To)).Distinct().OrderBy(x => x.From.Kind).ThenBy(x => x.From.Id)
                .ThenBy(x => x.Relation).ThenBy(x => x.To.Kind).ThenBy(x => x.To.Id).ToArray());
    }

    private static bool ValidText(string? value) => !string.IsNullOrWhiteSpace(value) && value == value.Trim();
}
