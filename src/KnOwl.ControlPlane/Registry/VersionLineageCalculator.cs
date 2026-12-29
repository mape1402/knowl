using KnOwl.Contracts.Registry;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Computes transitive impact from explicit, versioned inventory dependencies.</summary>
public static class VersionLineageCalculator
{
    /// <summary>Follows declared replacements without selecting between ambiguous or cyclic links.</summary>
    public static VersionLineage Lineage(InventoryVersion target, IEnumerable<VersionDeprecation> deprecations)
    {
        Validate(target);
        ArgumentNullException.ThrowIfNull(deprecations);
        var entries = deprecations.ToArray();
        var index = new Dictionary<(string Kind, Guid Id), VersionDeprecation>();
        var identities = new Dictionary<(string Kind, Guid Id), InventoryVersion>();
        AddIdentity(target);
        foreach (var entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry);
            Validate(entry.Version); AddIdentity(entry.Version);
            if (entry.Replacement is { } replacement)
            {
                Validate(replacement); AddIdentity(replacement);
                if (replacement.Kind != entry.Version.Kind) throw new ArgumentException("A replacement must have the same kind.");
            }
            if (!index.TryAdd((entry.Version.Kind, entry.Version.Id), entry))
                throw new InvalidOperationException("More than one deprecation exists for this version.");
        }
        var result = new List<VersionDeprecation>();
        var visited = new HashSet<(string, Guid)>();
        var current = target;
        while (index.TryGetValue((current.Kind, current.Id), out var entry))
        {
            if (!visited.Add((current.Kind, current.Id))) throw new InvalidOperationException("Replacement lineage contains a cycle.");
            result.Add(entry);
            if (entry.Replacement is null) break;
            current = entry.Replacement;
        }
        return new(target, result.AsReadOnly());

        void AddIdentity(InventoryVersion version)
        {
            var id = (version.Kind, version.Id);
            if (identities.TryGetValue(id, out var existing) && existing != version)
                throw new InvalidOperationException("The same inventory identity has conflicting explicit details.");
            identities[id] = version;
        }
    }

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
