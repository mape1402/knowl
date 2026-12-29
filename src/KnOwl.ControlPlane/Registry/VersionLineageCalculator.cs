using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Computes transitive impact from explicit, versioned inventory dependencies.</summary>
public static class VersionLineageCalculator
{
    /// <summary>Returns each known dependent once; missing or conflicting identity details fail explicitly.</summary>
    public static VersionImpact Impact(InventoryVersion target, IEnumerable<VersionDependency> dependencies)
    {
        Validate(target);
        ArgumentNullException.ThrowIfNull(dependencies);
        var identities = new Dictionary<(string Kind, Guid Id), InventoryVersion>();
        Add(target);
        var edges = dependencies.ToArray();
        foreach (var edge in edges)
        {
            ArgumentNullException.ThrowIfNull(edge);
            Validate(edge.Target); Validate(edge.Dependent);
            Add(edge.Target); Add(edge.Dependent);
        }
        var found = new HashSet<(string, Guid)> { (target.Kind, target.Id) };
        var pending = new Queue<InventoryVersion>(); pending.Enqueue(target);
        var result = new List<InventoryVersion>();
        while (pending.TryDequeue(out var current))
            foreach (var edge in edges.Where(x => x.Target.Kind == current.Kind && x.Target.Id == current.Id))
                if (found.Add((edge.Dependent.Kind, edge.Dependent.Id)))
                { result.Add(edge.Dependent); pending.Enqueue(edge.Dependent); }
        return new(target, result.OrderBy(x => x.Kind, StringComparer.Ordinal).ThenBy(x => x.Key, StringComparer.Ordinal).ThenBy(x => x.VersionNumber, StringComparer.Ordinal).ThenBy(x => x.Id).ToArray());

        void Add(InventoryVersion version)
        {
            var id = (version.Kind, version.Id);
            if (identities.TryGetValue(id, out var existing) && existing != version)
                throw new InvalidOperationException("The same inventory identity has conflicting explicit details.");
            identities[id] = version;
        }
    }

    private static void Validate(InventoryVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        if (version.Id == Guid.Empty || string.IsNullOrWhiteSpace(version.Kind) || string.IsNullOrWhiteSpace(version.Key) ||
            string.IsNullOrWhiteSpace(version.VersionNumber) || string.IsNullOrWhiteSpace(version.OwnerTeam))
            throw new ArgumentException("Kind, identity, key, version and owner are required.");
    }
}
