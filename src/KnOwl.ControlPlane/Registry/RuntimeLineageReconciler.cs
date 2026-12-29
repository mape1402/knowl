using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Compares explicitly identified runtime observations with recorded map relationships.</summary>
public static class RuntimeLineageReconciler
{
    /// <summary>Classifies observations without changing the designed map or treating absent observations as failures.</summary>
    public static RuntimeLineageReconciliation Compare(BackendMapGraph designed, IEnumerable<BackendMapEdge> observed)
    {
        ArgumentNullException.ThrowIfNull(designed);
        ArgumentNullException.ThrowIfNull(observed);
        ArgumentNullException.ThrowIfNull(designed.Nodes);
        ArgumentNullException.ThrowIfNull(designed.Edges);
        if (designed.Nodes.Any(n => n is null || n.Id is null || string.IsNullOrWhiteSpace(n.Key) ||
            string.IsNullOrWhiteSpace(n.VersionNumber) || string.IsNullOrWhiteSpace(n.OwnerTeam)))
            throw new ArgumentException("Every map version needs an identity, key, version and owner.");
        var nodes = designed.Nodes.Select(n => n.Id).ToHashSet();
        if (nodes.Count != designed.Nodes.Count) throw new InvalidOperationException("The designed map has duplicate identities.");
        if (nodes.Any(id => id.Id == Guid.Empty || !Enum.IsDefined(id.Kind))) throw new ArgumentException("Map identities must be explicit.");
        var known = designed.Edges.ToHashSet();
        if (known.Any(e => e is null || e.From is null || e.To is null || !Enum.IsDefined(e.Relation) || !nodes.Contains(e.From) || !nodes.Contains(e.To)))
            throw new InvalidOperationException("The designed map contains an invalid or dangling relationship.");
        var matched = new List<BackendMapEdge>();
        var drift = new List<RuntimeLineageDrift>();
        foreach (var edge in observed.Distinct())
        {
            if (edge is null || edge.From is null || edge.To is null || edge.From.Id == Guid.Empty || edge.To.Id == Guid.Empty ||
                !Enum.IsDefined(edge.From.Kind) || !Enum.IsDefined(edge.To.Kind) || !Enum.IsDefined(edge.Relation))
                throw new ArgumentException("Every observation needs explicit endpoint identities and a relation.");
            if (edge.Relation == BackendMapRelationKind.CallsChild &&
                (edge.From.Kind != BackendMapNodeKind.Orchestration || edge.To.Kind != BackendMapNodeKind.Orchestration))
                throw new ArgumentException("A child call must identify two orchestration versions.");
            if (known.Contains(edge)) { matched.Add(edge); continue; }
            var reasons = new List<RuntimeLineageDriftKind>();
            if (!nodes.Contains(edge.From)) reasons.Add(RuntimeLineageDriftKind.UnknownSource);
            if (!nodes.Contains(edge.To)) reasons.Add(RuntimeLineageDriftKind.UnknownTarget);
            reasons.Add(edge.Relation == BackendMapRelationKind.CallsChild ? RuntimeLineageDriftKind.UnlinkedChild : RuntimeLineageDriftKind.UndeclaredRelationship);
            drift.Add(new(edge, reasons.AsReadOnly()));
        }
        return new(matched.AsReadOnly(), drift.AsReadOnly());
    }
}
