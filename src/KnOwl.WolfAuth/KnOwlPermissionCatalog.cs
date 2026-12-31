using global::WolfAuth;

namespace KnOwl.WolfAuth;

/// <summary>Defines namespaced KnOwl permissions and explicit default role grants without assigning any role.</summary>
public sealed class KnOwlPermissionCatalog
{
    /// <summary>Gets the versioned permission definitions registered with the reusable WolfAuth registry.</summary>
    public IReadOnlyList<WolfAuthPermission> Permissions { get; }

    /// <summary>Gets Viewer, Contributor, Reviewer, Operator and Administrator definitions.</summary>
    public IReadOnlyList<WolfAuthRole> Roles { get; }

    /// <summary>Initializes default definitions and optional metadata replacements for existing stable keys.</summary>
    public KnOwlPermissionCatalog(IEnumerable<WolfAuthPermission>? overrides = null)
    {
        string[] reads = ["portal.read", "schema-types.read", "metadata.read", "events.read", "commands.read",
            "contracts.read", "contract-versions.read", "reviews.read", "artifacts.read", "releases.read",
            "runtime-nodes.read", "runtime-artifacts.read", "documentation.read", "documentation.download", "registry.read"];
        string[] contributions = ["schema-types.write", "metadata.write", "events.write", "commands.write",
            "contracts.write", "contract-versions.create", "contract-versions.edit", "contract-versions.submit",
            "artifacts.build", "documentation.write", "registry.write"];
        string[] reviews = ["reviews.write", "contract-versions.review", "contract-versions.approve",
            "contract-versions.reject", "contract-versions.apply"];
        string[] operations = ["releases.create", "releases.execute", "runtime-nodes.manage", "runtime-connections.manage",
            "runtime-artifacts.apply", "contract-versions.promote", "contract-versions.release", "audit.read",
            "contract-versions.distribute", "artifacts.distribute", "documentation.publish"];
        string[] administration = ["security.read", "security.write", "security.override", "ownership.transfer"];
        var all = reads.Concat(contributions).Concat(reviews).Concat(operations).Concat(administration).ToArray();
        var definitions = all.ToDictionary(key => new WolfAuthPermissionKey("knowl." + key), key => new WolfAuthPermission
        {
            Key = new("knowl." + key), Version = 1, Category = "KnOwl / " + key.Split('.')[0],
            DisplayName = "KnOwl " + key,
            RiskLevel = administration.Contains(key) ? WolfAuthPermissionRiskLevel.Critical :
                reviews.Contains(key) || operations.Contains(key) ? WolfAuthPermissionRiskLevel.High :
                contributions.Contains(key) ? WolfAuthPermissionRiskLevel.Medium : WolfAuthPermissionRiskLevel.Low
        });
        var replacements = (overrides ?? []).ToDictionary(item => item.Key);
        foreach (var pair in replacements)
        {
            if (!definitions.ContainsKey(pair.Key) || pair.Value.Version < 1 || !Enum.IsDefined(pair.Value.RiskLevel))
                throw new ArgumentException("Catalog overrides require an existing key, positive version and defined risk.", nameof(overrides));
            definitions[pair.Key] = pair.Value;
        }
        Permissions = Array.AsReadOnly(definitions.Values.ToArray());
        Roles = Array.AsReadOnly(new[]
        {
            CreateRole("viewer", "Viewer", reads),
            CreateRole("contributor", "Contributor", reads.Concat(contributions)),
            CreateRole("reviewer", "Reviewer", reads.Concat(reviews)),
            CreateRole("operator", "Operator", reads.Concat(operations)),
            CreateRole("administrator", "Administrator", all)
        });
    }

    private WolfAuthRole CreateRole(string key, string displayName, IEnumerable<string> permissions) => new()
    {
        Key = new("knowl." + key), DisplayName = displayName, IsSystem = true,
        Permissions = permissions.Select(permission => new WolfAuthPermissionGrant
            { PermissionKey = new("knowl." + permission), Source = WolfAuthGrantSource.Role, RoleKey = new WolfAuthRoleKey("knowl." + key) }).ToArray()
    };
}
