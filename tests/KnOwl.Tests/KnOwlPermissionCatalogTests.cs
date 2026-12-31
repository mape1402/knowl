using KnOwl.Contracts.Authorization;
using KnOwl.WolfAuth;
using WolfAuth;
using WolfAuth.AspNetCore;
using Xunit;

namespace KnOwl.Tests;

/// <summary>Checks namespaced catalog metadata, explicit least-privilege roles and host policy compatibility.</summary>
public sealed class KnOwlPermissionCatalogTests
{
    /// <summary>Every required domain is namespaced, versioned and registered through WolfAuth.</summary>
    [Fact]
    public void CatalogCoversRequiredDomainsWithoutDuplicateKeys()
    {
        var catalog = new KnOwlPermissionCatalog();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions(catalog).Build();
        Assert.Equal(catalog.Permissions.Count, registry.Permissions.Count);
        Assert.Equal(catalog.Permissions.Count, catalog.Permissions.Select(item => item.Key).Distinct().Count());
        Assert.All(catalog.Permissions, item => { Assert.StartsWith("knowl.", item.Key.Value); Assert.True(item.Version > 0); });
        foreach (var domain in new[] { "schema-types", "metadata", "events", "commands", "contracts", "contract-versions",
            "reviews", "artifacts", "releases", "runtime-nodes", "documentation", "security" })
            Assert.Contains(catalog.Permissions, item => item.Key.Value.StartsWith("knowl." + domain + ".", StringComparison.Ordinal));
        Assert.Equal(new[] { "knowl.administrator", "knowl.contributor", "knowl.operator", "knowl.reviewer", "knowl.viewer" },
            catalog.Roles.Select(role => role.Key.Value).OrderBy(key => key, StringComparer.Ordinal));
        Assert.All(catalog.Roles, role => Assert.All(role.Permissions,
            grant => Assert.Contains(catalog.Permissions, permission => permission.Key == grant.PermissionKey)));
    }

    /// <summary>Actual WolfAuth decisions enforce the explicit default role boundaries.</summary>
    [Theory]
    [InlineData("viewer", "schema-types.read", true)]
    [InlineData("viewer", "schema-types.write", false)]
    [InlineData("contributor", "schema-types.write", true)]
    [InlineData("contributor", "contract-versions.submit", true)]
    [InlineData("contributor", "contract-versions.approve", false)]
    [InlineData("contributor", "contract-versions.apply", false)]
    [InlineData("reviewer", "contract-versions.approve", true)]
    [InlineData("reviewer", "contract-versions.apply", true)]
    [InlineData("reviewer", "schema-types.write", false)]
    [InlineData("operator", "contract-versions.approve", false)]
    [InlineData("operator", "contract-versions.distribute", true)]
    [InlineData("operator", "security.override", false)]
    [InlineData("administrator", "security.override", true)]
    [InlineData("administrator", "ownership.transfer", true)]
    public async Task DefaultRolesHaveExplicitActionBoundaries(string role, string action, bool allowed)
    {
        var subject = Subject();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var store = new WolfAuthInMemoryPersistenceStore([new() { Subject = subject }], [new()
        {
            AssignmentId = "role", TargetKind = WolfAuthAssignmentTargetKind.Subject, SubjectId = subject.SubjectId,
            GrantKind = WolfAuthAssignmentGrantKind.Role, RoleKey = new("knowl." + role)
        }]);
        var evaluator = new WolfAuthEvaluator(registry, new WolfAuthEffectiveAccessResolver(store, registry));
        Assert.Equal(allowed, (await evaluator.CanAsync(WolfAuthEvaluationContext.ForPermission(subject, new("knowl." + action)))).IsAllowed);
    }

    /// <summary>Catalog registration alone never grants a role or permission to an authenticated known subject.</summary>
    [Fact]
    public async Task RegistrationDoesNotGrantAccess()
    {
        var subject = Subject();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var store = new WolfAuthInMemoryPersistenceStore([new() { Subject = subject }]);
        var evaluator = new WolfAuthEvaluator(registry, new WolfAuthEffectiveAccessResolver(store, registry));
        Assert.False((await evaluator.CanAsync(WolfAuthEvaluationContext.ForPermission(subject, "knowl.schema-types.read"))).IsAllowed);
        Assert.All(registry.Roles, role => Assert.NotEqual(WolfAuthRoleKey.Administrator, role.Key));
    }

    /// <summary>A stable permission key can carry newer or deprecated metadata without a KnOwl-specific WolfAuth core type.</summary>
    [Fact]
    public void CatalogMetadataCanBeVersionedAndDeprecated()
    {
        var original = new KnOwlPermissionCatalog().Permissions.Single(item => item.Key == new WolfAuthPermissionKey("knowl.events.write"));
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions(new([original with { Version = 2, IsDeprecated = true }])).Build();
        Assert.True(registry.TryGetPermission(original.Key, out var updated));
        Assert.Equal(2, updated!.Version);
        Assert.True(updated.IsDeprecated);
        Assert.Equal(original.Key, updated.Key);
    }

    /// <summary>Invalid metadata cannot silently replace a catalog permission.</summary>
    [Theory]
    [InlineData("key")]
    [InlineData("version")]
    [InlineData("risk")]
    public void InvalidMetadataOverrideIsRejected(string invalid)
    {
        var original = new KnOwlPermissionCatalog().Permissions[0];
        var replacement = invalid switch
        {
            "key" => original with { Key = "other.permission" },
            "version" => original with { Version = 0 },
            _ => original with { RiskLevel = (WolfAuthPermissionRiskLevel)99 }
        };
        Assert.Throws<ArgumentException>(() => new KnOwlPermissionCatalog([replacement]));
    }

    /// <summary>Duplicate metadata replacements and duplicate registry installation are explicit configuration errors.</summary>
    [Fact]
    public void DuplicateCatalogInstallationIsRejected()
    {
        var permission = new KnOwlPermissionCatalog().Permissions[0];
        Assert.Throws<ArgumentException>(() => new KnOwlPermissionCatalog([permission, permission]));
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions();
        Assert.Throws<WolfAuthDuplicateRegistrationException>(() => registry.AddKnOwlPermissions());
    }

    /// <summary>Coarse policy defaults round-trip through the real WolfAuth codec and retain explicit host configuration.</summary>
    [Fact]
    public void PolicyMappingPreservesExistingHostOptions()
    {
        var options = new KnOwlApiAuthorizationOptions { FallbackPolicy = "host-fallback", SchemaTypesReadPolicy = "host-read",
            SchemaTypesWritePolicy = "host-write", MetadataWritePolicy = "" };
        var codec = new WolfAuthPolicyNameCodec();
        var mapped = new KnOwlWolfAuthPolicyMapper(codec).ApplyDefaults(options);
        Assert.Same(options, mapped);
        Assert.Equal("host-fallback", mapped.FallbackPolicy);
        Assert.Equal("host-read", mapped.SchemaTypesReadPolicy);
        Assert.Equal("host-write", mapped.SchemaTypesWritePolicy);
        Assert.Equal("", mapped.MetadataWritePolicy);
        Assert.True(codec.TryParse(mapped.EventsWritePolicy!, out var decoded));
        Assert.Equal(new WolfAuthPermissionKey("knowl.events.write"), decoded.PermissionKey);
        Assert.Null(new KnOwlApiAuthorizationOptions().FallbackPolicy);
    }

    /// <summary>Every populated policy default resolves to an actual catalog permission.</summary>
    [Fact]
    public void EveryPolicyDefaultReferencesTheCatalog()
    {
        var codec = new WolfAuthPolicyNameCodec();
        var options = new KnOwlWolfAuthPolicyMapper(codec).ApplyDefaults(new());
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        foreach (var property in typeof(KnOwlApiAuthorizationOptions).GetProperties().Where(property => property.Name != nameof(options.FallbackPolicy)))
        {
            var policy = Assert.IsType<string>(property.GetValue(options));
            Assert.True(codec.TryParse(policy, out var parsed));
            Assert.True(registry.TryGetPermission(parsed.PermissionKey!.Value, out _));
        }
        Assert.DoesNotContain(typeof(KnOwlApiAuthorizationOptions).Assembly.GetReferencedAssemblies(),
            reference => reference.Name!.StartsWith("WolfAuth", StringComparison.Ordinal));
    }

    private WolfAuthSubject Subject() => new() { SubjectId = "known", Provider = "test", ExternalUserId = "known" };
}
