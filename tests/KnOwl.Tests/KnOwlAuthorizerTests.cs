using KnOwl.Contracts.Authorization;
using KnOwl.WolfAuth;
using Microsoft.Extensions.Logging.Abstractions;
using WolfAuth;
using WolfAuth.AspNetCore;
using Xunit;

namespace KnOwl.Tests;

/// <summary>Checks current-actor binding, default denial, explicit development mode and durable denied-attempt evidence.</summary>
public sealed class KnOwlAuthorizerTests
{
    /// <summary>The same decision port enforces actual WolfAuth role assignments and audits denied actions.</summary>
    [Theory]
    [InlineData("contributor", "contract-versions.approve", false)]
    [InlineData("reviewer", "contract-versions.approve", true)]
    [InlineData("operator", "contract-versions.approve", false)]
    [InlineData("viewer", "schema-types.write", false)]
    [InlineData("contributor", "schema-types.write", true)]
    public async Task AdapterUsesActualRolesAndAuditsDenial(string role, string permission, bool allowed)
    {
        var subject = Subject();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var store = new WolfAuthInMemoryPersistenceStore([new() { Subject = subject }], [new()
        {
            AssignmentId = "role", TargetKind = WolfAuthAssignmentTargetKind.Subject, SubjectId = subject.SubjectId,
            GrantKind = WolfAuthAssignmentGrantKind.Role, RoleKey = new("knowl." + role)
        }]);
        var evaluator = new WolfAuthEvaluator(registry, new WolfAuthEffectiveAccessResolver(store, registry));
        var adapter = Create(evaluator, store, registry, subject);
        var result = await adapter.AuthorizeAsync(new() { PermissionKey = "knowl." + permission });
        Assert.Equal(allowed, result.IsAllowed);
        Assert.Equal("server-actor", result.ActorId);
        Assert.Equal("v1", result.PolicyVersion);
        if (!allowed)
        {
            var audit = Assert.Single(await store.GetRecentAsync());
            Assert.False(audit.Succeeded);
            Assert.Equal(subject.SubjectId, audit.ActorSubjectId);
            Assert.Equal(result.Reason, audit.Metadata["decisionReason"]);
            Assert.Equal("v1", audit.Metadata["policyVersion"]);
            Assert.Equal("KnOwl.authorization", audit.Metadata["component"]);
        }
    }

    /// <summary>An explicit support action needs both ordinary operation permission and the separate override permission.</summary>
    [Theory]
    [InlineData("administrator", true)]
    [InlineData("contributor", false)]
    [InlineData("viewer", false)]
    public async Task OwnershipOverrideIsExplicitAndAudited(string role, bool allowed)
    {
        var subject = Subject();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var store = new WolfAuthInMemoryPersistenceStore([new() { Subject = subject }], [new()
        {
            AssignmentId = "role", TargetKind = WolfAuthAssignmentTargetKind.Subject, SubjectId = subject.SubjectId,
            GrantKind = WolfAuthAssignmentGrantKind.Role, RoleKey = new("knowl." + role)
        }]);
        var evaluator = new WolfAuthEvaluator(registry, new WolfAuthEffectiveAccessResolver(store, registry));
        var adapter = Create(evaluator, store, registry, subject);
        var resourceKey = "knowl/schema-type/" + Guid.NewGuid().ToString("N");
        var result = await adapter.AuthorizeAsync(new()
        {
            PermissionKey = "knowl.schema-types.write", ResourceKey = resourceKey,
            OverrideReason = "INC-123: repair explicitly approved by support", RecordAttempt = !allowed
        });
        Assert.Equal(allowed, result.IsAllowed);
        Assert.Equal(allowed, result.IsOverride);
        var audit = Assert.Single(await store.GetRecentAsync());
        Assert.Equal(allowed, audit.Succeeded);
        Assert.Equal(resourceKey, audit.Metadata["resourceKey"]);
        if (allowed)
        {
            Assert.Equal("INC-123: repair explicitly approved by support", audit.Metadata["overrideReason"]);
            Assert.Equal("explicit-ownership-override", audit.Metadata["decisionReason"]);
        }
    }

    /// <summary>A generic core Administrator override is insufficient without explicit host intent.</summary>
    [Fact]
    public async Task ImplicitAdministratorOverrideIsDenied()
    {
        var store = new WolfAuthInMemoryPersistenceStore();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var result = await Create(new Evaluator("implicit-override"), store, registry, Subject()).AuthorizeAsync(new()
        { PermissionKey = "knowl.schema-types.write", ResourceKey = "knowl/schema-type/" + Guid.NewGuid().ToString("N") });
        Assert.False(result.IsAllowed);
        Assert.Equal("explicit-override-required", result.Reason);
        Assert.False(Assert.Single(await store.GetRecentAsync()).Succeeded);
    }

    /// <summary>Errors, degraded allows and inconsistent returned decisions never authorize operations.</summary>
    [Theory]
    [InlineData("throw")]
    [InlineData("null")]
    [InlineData("degraded")]
    [InlineData("reason")]
    [InlineData("consistency")]
    [InlineData("permission")]
    [InlineData("scope")]
    [InlineData("version")]
    public async Task UntrustedProviderResultsFailClosed(string behavior)
    {
        var store = new WolfAuthInMemoryPersistenceStore();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var result = await Create(new Evaluator(behavior), store, registry, Subject())
            .AuthorizeAsync(new() { PermissionKey = "knowl.schema-types.read" });
        Assert.False(result.IsAllowed);
        var audit = Assert.Single(await store.GetRecentAsync());
        Assert.False(audit.Succeeded);
        Assert.DoesNotContain("sensitive-test-marker", string.Join(" ", audit.Metadata.Values) + audit.Message);
    }

    /// <summary>Missing identity, version or namespaced metadata stops before the policy evaluator.</summary>
    [Theory]
    [InlineData("actor")]
    [InlineData("version")]
    [InlineData("namespace")]
    [InlineData("unknown")]
    public async Task MissingContextDoesNotEvaluate(string missing)
    {
        var store = new WolfAuthInMemoryPersistenceStore();
        var evaluator = new Evaluator("allow");
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var adapter = new KnOwlWolfAuthAuthorizer(evaluator, new Actors(missing == "actor" ? null : Subject()), registry,
            new() { PolicyVersion = missing == "version" ? null : "v1" }, store, store, NullLogger<KnOwlWolfAuthAuthorizer>.Instance);
        Assert.False((await adapter.AuthorizeAsync(new() { PermissionKey = missing == "namespace" ? "other.read" :
            missing == "unknown" ? "knowl.missing" : "knowl.schema-types.read" })).IsAllowed);
        Assert.Equal(0, evaluator.Calls);
    }

    /// <summary>A failed audit commit cannot turn into permission to mutate product state.</summary>
    [Fact]
    public async Task AuditFailureFailsClosed()
    {
        var store = new WolfAuthInMemoryPersistenceStore();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var adapter = new KnOwlWolfAuthAuthorizer(new Evaluator("allow"), new Actors(Subject()), registry,
            new() { PolicyVersion = "v1" }, store, new FailedUnit(), NullLogger<KnOwlWolfAuthAuthorizer>.Instance);
        var result = await adapter.AuthorizeAsync(new() { PermissionKey = "knowl.schema-types.read" });
        Assert.False(result.IsAllowed);
        Assert.Equal("audit-unavailable", result.Reason);
    }

    /// <summary>UI visibility checks do not force operation-attempt audit commits.</summary>
    [Fact]
    public async Task VisibilityCheckDoesNotForceAudit()
    {
        var store = new WolfAuthInMemoryPersistenceStore();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var adapter = new KnOwlWolfAuthAuthorizer(new Evaluator("allow"), new Actors(Subject()), registry,
            new() { PolicyVersion = "v1" }, store, new FailedUnit(), NullLogger<KnOwlWolfAuthAuthorizer>.Instance);
        Assert.True((await adapter.AuthorizeAsync(new() { PermissionKey = "knowl.schema-types.read", RecordAttempt = false })).IsAllowed);
        Assert.Empty(await store.GetRecentAsync());
    }

    /// <summary>Absent providers deny rather than silently creating a permissive production fallback.</summary>
    [Fact]
    public async Task MissingProviderIsDenied()
    {
        IKnOwlAuthorizer authorizer = new KnOwlDenyAuthorizer();
        Assert.False((await authorizer.AuthorizeAsync(new() { PermissionKey = "knowl.schema-types.read" })).IsAllowed);
    }

    /// <summary>Only explicitly named development/test environments can construct the permissive adapter.</summary>
    [Theory]
    [InlineData("Development", true)]
    [InlineData("Testing", true)]
    [InlineData("Test", true)]
    [InlineData("Production", false)]
    [InlineData("Staging", false)]
    [InlineData("", false)]
    public async Task DevelopmentModeMustBeExplicit(string environment, bool permitted)
    {
        if (!permitted) Assert.Throws<InvalidOperationException>(() => new KnOwlDevelopmentAuthorizer(environment));
        else Assert.True((await new KnOwlDevelopmentAuthorizer(environment)
            .AuthorizeAsync(new() { PermissionKey = "knowl.schema-types.read" })).IsAllowed);
    }

    /// <summary>Caller cancellation remains cancellation rather than a fabricated authorization decision.</summary>
    [Fact]
    public async Task CallerCancellationPropagates()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var store = new WolfAuthInMemoryPersistenceStore();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var adapter = Create(new Evaluator("allow"), store, registry, Subject());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => adapter.AuthorizeAsync(new()
            { PermissionKey = "knowl.schema-types.read" }, cancellation.Token).AsTask());
    }

    private KnOwlWolfAuthAuthorizer Create(IWolfAuthEvaluator evaluator, WolfAuthInMemoryPersistenceStore store,
        IWolfAuthPermissionRegistry registry, WolfAuthSubject actor) => new(evaluator, new Actors(actor), registry,
            new() { PolicyVersion = "v1" }, store, store, NullLogger<KnOwlWolfAuthAuthorizer>.Instance);
    private WolfAuthSubject Subject() => new() { SubjectId = "server-actor", Provider = "test", ExternalUserId = "server-actor" };
    private sealed class Actors(WolfAuthSubject? actor) : IWolfAuthCurrentSubjectAccessor
    {
        public ValueTask<WolfAuthSubject?> GetCurrentSubjectAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(actor);
    }
    private sealed class FailedUnit : IWolfAuthUnitOfWork
    {
        public ValueTask<int> CommitAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException("Controlled audit failure.");
    }
    private sealed class Evaluator(string behavior) : IWolfAuthEvaluator
    {
        public int Calls { get; private set; }
        public ValueTask<WolfAuthEvaluationResult> CanAsync(WolfAuthEvaluationContext context, CancellationToken cancellationToken = default)
        {
            Calls++;
            if (behavior == "throw") throw new InvalidOperationException("sensitive-test-marker");
            var allowed = WolfAuthEvaluationResult.Allow(WolfAuthEvaluationReason.Allowed, permissionKey: context.PermissionKey)
                with { PolicyVersion = "v1" };
            return ValueTask.FromResult(behavior switch
            {
                "null" => null!,
                "degraded" => allowed with { Reason = WolfAuthEvaluationReason.AllowedByDegradedCache },
                "reason" => allowed with { Reason = (WolfAuthEvaluationReason)99 },
                "consistency" => allowed with { IsAllowed = false },
                "permission" => allowed with { PermissionKey = "other.permission" },
                "scope" => allowed with { ScopeKey = "other.scope" },
                "version" => allowed with { PolicyVersion = "other.version" },
                "implicit-override" => allowed with { Reason = WolfAuthEvaluationReason.AllowedByAdministratorOverride },
                _ => allowed
            });
        }
        public ValueTask<WolfAuthEffectiveAccess> GetEffectiveAccessAsync(WolfAuthSubject subject, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
