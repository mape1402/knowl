using System.Security.Claims;
using KnOwl.Contracts.Auditing;
using KnOwl.Contracts.Authorization;

namespace KnOwl.Tests;

/// <summary>Verifies trusted audit identity, append-only evidence and visibility before export.</summary>
public sealed class KnOwlAuditContractTests
{
    private readonly string _root = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.EventDefinition, Guid.NewGuid());

    /// <summary>A background scope has an explicit system actor and fresh correlation.</summary>
    [Fact]
    public void BackgroundScopeUsesExplicitSystemIdentity()
    {
        var context = new KnOwlAuditContext();
        Assert.Equal("system", context.ActorId);
        Assert.NotEqual(Guid.Empty, context.CorrelationId);
        Assert.NotEqual(context.CorrelationId, new KnOwlAuditContext().CorrelationId);
    }

    /// <summary>A host principal contributes its stable identifier instead of a generic API actor.</summary>
    [Fact]
    public void AuthenticatedPrincipalUsesItsStableIdentifier()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([
            new(ClaimTypes.NameIdentifier, "actor-42"), new(ClaimTypes.Name, "Display Name")], "host"));
        var context = new KnOwlAuditContext();
        context.Initialize(principal);
        Assert.Equal("actor-42", context.ActorId);
    }

    /// <summary>A verified reusable authorizer can supply the same actor used by identity audit.</summary>
    [Fact]
    public void VerifiedAuthorizerActorIsPreserved()
    {
        var context = new KnOwlAuditContext();
        context.Initialize(new ClaimsPrincipal(), "host-subject");
        Assert.Equal("host-subject", context.ActorId);
    }

    /// <summary>An unauthenticated HTTP scope is explicitly anonymous.</summary>
    [Fact]
    public void MissingPrincipalIdentityIsExplicitlyAnonymous()
    {
        var context = new KnOwlAuditContext();
        context.Initialize(new ClaimsPrincipal());
        Assert.Equal("anonymous", context.ActorId);
    }

    /// <summary>Only a valid single GUID changes the correlation context.</summary>
    [Fact]
    public void CorrelationHeaderUsesTheCommonGuidConvention()
    {
        var context = new KnOwlAuditContext();
        var expected = Guid.NewGuid();
        context.PrepareCorrelation(expected.ToString("D"));
        context.PrepareCorrelation("arbitrary-token");
        context.PrepareCorrelation(Guid.Empty.ToString());
        context.PrepareCorrelation(expected + "," + Guid.NewGuid());
        Assert.Equal(expected, context.CorrelationId);
    }

    /// <summary>A scope cannot silently change its actor after work starts.</summary>
    [Fact]
    public void InitializedIdentityCannotBeReplaced()
    {
        var context = new KnOwlAuditContext();
        context.Initialize("host-actor");
        Assert.Throws<InvalidOperationException>(() => context.Initialize("another-actor"));
        Assert.Throws<InvalidOperationException>(() => context.PrepareCorrelation(Guid.NewGuid().ToString()));
    }

    /// <summary>Nested scopes restore the parent action and retain the logical operation identity.</summary>
    [Fact]
    public void NestedOperationRestoresItsParent()
    {
        var context = new KnOwlAuditContext();
        using (context.BeginOperation("submit"))
        {
            var id = context.CurrentOperationId;
            using (context.BeginOperation("review"))
            {
                Assert.Equal("review", context.CurrentAction);
                Assert.Equal(id, context.CurrentOperationId);
            }
            Assert.Equal("submit", context.CurrentAction);
        }
        Assert.Null(context.CurrentAction);
        Assert.Null(context.CurrentOperationId);
    }

    /// <summary>Independent asynchronous operations do not share an ambient action.</summary>
    [Fact]
    public async Task ConcurrentOperationScopesRemainIsolated()
    {
        var context = new KnOwlAuditContext();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var count = 0;
        async Task<(string?, Guid?)> Run(string action)
        {
            using var scope = context.BeginOperation(action);
            if (Interlocked.Increment(ref count) == 2) entered.SetResult();
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            return (context.CurrentAction, context.CurrentOperationId);
        }
        var results = await Task.WhenAll(Run("create"), Run("edit"));
        Assert.Equal("create", results[0].Item1);
        Assert.Equal("edit", results[1].Item1);
        Assert.NotEqual(results[0].Item2, results[1].Item2);
        Assert.Null(context.CurrentAction);
    }

    /// <summary>A product event retains exact actor, resource and immutable version references.</summary>
    [Fact]
    public async Task WriterRecordsTrustedActorAndProductReferences()
    {
        var store = new KnOwlInMemoryOperationAuditPartition();
        var context = new KnOwlAuditContext();
        var correlation = Guid.NewGuid();
        context.Initialize("operator-7", correlation);
        await new KnOwlOperationAuditWriter(store, context).RecordAsync(
            new("approve", "event", "resource-1", "knowl.events.read", _root, "version-2", "artifact-3"), "succeeded");
        var entry = Assert.Single(await store.ReadRecentAsync(10));
        Assert.Equal("operator-7", entry.ActorId);
        Assert.Equal(correlation, entry.CorrelationId);
        Assert.Equal("resource-1", entry.ResourceId);
        Assert.Equal(_root, entry.ResourceKey);
        Assert.Equal("version-2", entry.VersionId);
        Assert.Equal("artifact-3", entry.ArtifactId);
        Assert.Equal("succeeded", entry.Result);
        Assert.Equal(DateTimeKind.Utc, entry.OccurredAtUtc.Kind);
    }

    /// <summary>Identity lifecycle actions cannot enter the product operation stream.</summary>
    [Theory]
    [InlineData("sign-in")]
    [InlineData("session-created")]
    public async Task WriterRejectsIdentityActions(string action)
    {
        var store = new KnOwlInMemoryOperationAuditPartition();
        var writer = new KnOwlOperationAuditWriter(store, new());
        await Assert.ThrowsAsync<ArgumentException>(() => writer.RecordAsync(
            new(action, "event", "resource", "knowl.events.read", _root), "succeeded"));
        Assert.Empty(await store.ReadRecentAsync(10));
    }

    /// <summary>Appending an existing event identity cannot replace earlier evidence.</summary>
    [Fact]
    public async Task StoreDoesNotReplaceEarlierEvents()
    {
        var store = new KnOwlInMemoryOperationAuditPartition();
        var entry = Entry(_root);
        await store.AppendAsync(entry);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.AppendAsync(entry with { ActorId = "replacement" }));
    }

    /// <summary>Mutating a caller's object or a returned object does not rewrite stored evidence.</summary>
    [Fact]
    public async Task TransientStorePreservesItsOwnSnapshot()
    {
        var store = new KnOwlInMemoryOperationAuditPartition();
        var entry = Entry(_root);
        await store.AppendAsync(entry);
        entry.ActorId = "changed-input";
        var read = Assert.Single(await store.ReadRecentAsync(10));
        read.ActorId = "changed-output";
        Assert.Equal("actor-1", Assert.Single(await store.ReadRecentAsync(10)).ActorId);
    }

    /// <summary>An audit permission denial prevents any read from the backing store.</summary>
    [Fact]
    public async Task QueryChecksAuditPermissionBeforeStorage()
    {
        var store = new CountingPartition();
        var query = new KnOwlAuditQueryService(store, new Authorizer((_, _) => false));
        await Assert.ThrowsAsync<KnOwlAuthorizationException>(() => query.ReadAsync(new()));
        Assert.Equal(0, store.Reads);
    }

    /// <summary>Ownership filtering runs before the requested output limit.</summary>
    [Fact]
    public async Task QueryFiltersInvisibleRootsBeforeTakingResults()
    {
        var store = new KnOwlInMemoryOperationAuditPartition();
        await store.AppendAsync(Entry("knowl/event/" + Guid.NewGuid().ToString("N")) with { OccurredAtUtc = DateTime.UtcNow.AddMinutes(1) });
        var visible = Entry(_root);
        await store.AppendAsync(visible);
        var query = new KnOwlAuditQueryService(store, new Authorizer((permission, root) =>
            permission == "knowl.audit.read" || root == _root));
        var entry = Assert.Single(await query.ReadAsync(new(Take: 1, IncludeIdentity: false)));
        Assert.Equal(visible.Id.ToString("N"), entry.Id);
    }

    /// <summary>A direct audit lookup of a nonowned root is forbidden rather than not found.</summary>
    [Fact]
    public async Task NonownerDirectQueryIsForbidden()
    {
        var query = new KnOwlAuditQueryService(new KnOwlInMemoryOperationAuditPartition(),
            new Authorizer((permission, _) => permission == "knowl.audit.read"));
        await Assert.ThrowsAsync<KnOwlAuthorizationException>(() => query.ReadAsync(new(ResourceKey: _root)));
    }

    /// <summary>Identity evidence needs its own permission even when operation evidence is visible.</summary>
    [Fact]
    public async Task IdentityStreamRequiresSecurityReadPermission()
    {
        var store = new KnOwlInMemoryOperationAuditPartition();
        var operation = Entry(_root);
        await store.AppendAsync(operation);
        var identity = new IdentitySource([new("identity-1", operation.ActorId, "PermissionEvaluated", "succeeded",
            DateTime.UtcNow, operation.CorrelationId)]);
        var query = new KnOwlAuditQueryService(store, new Authorizer((permission, _) => permission != "knowl.security.read"), identity);
        Assert.Equal("operation", Assert.Single(await query.ReadAsync(new())).Source);
        Assert.Equal(0, identity.Reads);
    }

    /// <summary>Side-by-side identity export includes only an actor, correlation and resource related to a visible operation.</summary>
    [Fact]
    public async Task IdentityExportDoesNotRevealUnrelatedEvidence()
    {
        var store = new KnOwlInMemoryOperationAuditPartition();
        var operation = Entry(_root);
        await store.AppendAsync(operation);
        var identity = new IdentitySource([
            new("related", operation.ActorId, "PermissionEvaluated", "succeeded", DateTime.UtcNow, operation.CorrelationId, _root),
            new("other-actor", "another-actor", "SignedIn", "succeeded", DateTime.UtcNow, operation.CorrelationId),
            new("other-correlation", operation.ActorId, "SignedIn", "succeeded", DateTime.UtcNow, Guid.NewGuid()),
            new("other-root", operation.ActorId, "PermissionEvaluated", "succeeded", DateTime.UtcNow, operation.CorrelationId, "knowl/event/" + Guid.NewGuid().ToString("N"))]);
        var result = await new KnOwlAuditQueryService(store, new Authorizer((_, _) => true), identity).ReadAsync(new());
        Assert.Equal(2, result.Count);
        Assert.Equal("related", Assert.Single(result, entry => entry.Source == "identity").Id);
    }

    /// <summary>A host can record and query operation audit with no WolfAuth source.</summary>
    [Fact]
    public async Task OperationOnlyHostDoesNotRequireIdentityPersistence()
    {
        var store = new KnOwlInMemoryOperationAuditPartition();
        var context = new KnOwlAuditContext();
        context.Initialize("host-operator");
        await new KnOwlOperationAuditWriter(store, context).RecordAsync(
            new("edit", "event", "event-1", "knowl.events.read", _root), "succeeded");
        var result = await new KnOwlAuditQueryService(store, new Authorizer((_, _) => true)).ReadAsync(new());
        Assert.Equal("host-operator", Assert.Single(result).ActorId);
    }

    /// <summary>A composite sends new evidence to a writable host partition, not a governance projection.</summary>
    [Fact]
    public async Task CompositeSkipsReadOnlyPartitionsWhenAppending()
    {
        var projection = new CountingPartition { CanAppend = false };
        var writable = new KnOwlInMemoryOperationAuditPartition();
        await new KnOwlCompositeOperationAuditStore([projection, writable]).AppendAsync(Entry(_root));
        Assert.Single(await writable.ReadRecentAsync(10));
        Assert.Equal(0, projection.Appends);
    }

    /// <summary>An unconfigured writer fails instead of silently dropping audit.</summary>
    [Fact]
    public async Task CompositeRequiresExplicitWritableStorage()
    {
        var composite = new KnOwlCompositeOperationAuditStore([]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => composite.AppendAsync(Entry(_root)));
    }

    /// <summary>Malformed limits never reach storage.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task QueryRejectsUnboundedLimits(int take)
    {
        var source = new CountingPartition();
        var query = new KnOwlAuditQueryService(source, new Authorizer((_, _) => true));
        await Assert.ThrowsAsync<ArgumentException>(() => query.ReadAsync(new(Take: take)));
        Assert.Equal(0, source.Reads);
    }

    private KnOwlOperationAuditEntry Entry(string root) => new()
    {
        OperationId = Guid.NewGuid(), ActorId = "actor-1", Action = "edit", ResourceType = "event", ResourceId = "event-1",
        ResourceKey = root, ViewPermission = "knowl.events.read", OccurredAtUtc = DateTime.UtcNow,
        Result = "succeeded", CorrelationId = Guid.NewGuid()
    };

    private sealed class Authorizer(Func<string, string?, bool> allow) : IKnOwlAuthorizer
    {
        public ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new KnOwlAuthorizationDecision { IsAllowed = allow(request.PermissionKey, request.ResourceKey),
                Reason = "explicit-host-policy", ActorId = "reader" });
    }

    private sealed class IdentitySource(IReadOnlyList<KnOwlIdentityAuditEntry> entries) : IKnOwlIdentityAuditSource
    {
        public int Reads { get; private set; }
        public Task<IReadOnlyList<KnOwlIdentityAuditEntry>> ReadRecentAsync(int take, CancellationToken cancellationToken = default)
        { Reads++; return Task.FromResult(entries); }
    }

    private sealed class CountingPartition : IKnOwlOperationAuditPartition
    {
        public bool CanAppend { get; init; } = true;
        public int Appends { get; private set; }
        public int Reads { get; private set; }
        public Task AppendAsync(KnOwlOperationAuditEntry entry, CancellationToken cancellationToken = default)
        { Appends++; return Task.CompletedTask; }
        public Task<IReadOnlyList<KnOwlOperationAuditEntry>> ReadRecentAsync(int take, CancellationToken cancellationToken = default)
        { Reads++; return Task.FromResult<IReadOnlyList<KnOwlOperationAuditEntry>>([]); }
    }
}
