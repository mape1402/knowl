using KnOwl.Contracts.Auditing;
using KnOwl.WolfAuth;
using WolfAuth;
using WolfAuth.AspNetCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace KnOwl.Tests;

/// <summary>Verifies separate optional identity evidence and read-only ownership projections from the reusable audit store.</summary>
public sealed class KnOwlWolfAuthAuditSourceTests
{
    /// <summary>The actual optional authorizer and product writer share one verified actor and request GUID.</summary>
    [Fact]
    public async Task AuthorizationAndProductDenialShareTrustedCorrelation()
    {
        var memory = new WolfAuthInMemoryPersistenceStore();
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var options = new WolfAuthOptions { PolicyVersion = "test-v1" };
        var evaluator = new WolfAuthEvaluator(registry, new WolfAuthEffectiveAccessResolver(memory, registry), options);
        var context = new KnOwlAuditContext();
        var correlation = Guid.NewGuid(); context.PrepareCorrelation(correlation.ToString());
        var authorizer = new KnOwlWolfAuthAuthorizer(context, evaluator, new Actors(), registry, options, memory, memory,
            NullLogger<KnOwlWolfAuthAuthorizer>.Instance);
        var decision = await authorizer.AuthorizeAsync(new() { PermissionKey = "knowl.unregistered.write" });
        Assert.False(decision.IsAllowed);
        var identity = Assert.Single(await memory.GetRecentAsync());
        var operations = new KnOwlInMemoryOperationAuditPartition();
        await new KnOwlOperationAuditWriter(operations, context).RecordAsync(new("edit", "event", "event-id", "knowl.events.read"), "denied");
        var operation = Assert.Single(await operations.ReadRecentAsync(10));
        Assert.Equal(identity.ActorSubjectId?.Value, operation.ActorId);
        Assert.Equal(correlation, operation.CorrelationId);
        Assert.Equal(correlation, Guid.Parse(identity.CorrelationId!));
    }

    /// <summary>A transferred owner remains a product operation without appearing twice as identity activity.</summary>
    [Fact]
    public async Task OwnershipEvidenceIsProjectedWithoutCopyingIt()
    {
        var store = new WolfAuthInMemoryPersistenceStore();
        var id = Guid.NewGuid();
        var root = $"knowl/event/{Guid.NewGuid():N}";
        await store.AppendAsync(new() { AuditId = id.ToString("N"), Action = WolfAuthAuditAction.ResourceOwnershipTransferred,
            ActorSubjectId = new("administrator"), Metadata = new Dictionary<string, string> { ["resourceKey"] = root, ["reason"] = "private-note" } });
        var source = new KnOwlWolfAuthAuditSource(store);
        var projected = Assert.Single(await source.ReadRecentAsync(100));
        Assert.Equal("ownership-transfer", projected.Action);
        Assert.Equal("administrator", projected.ActorId);
        Assert.Equal(root, projected.ResourceKey);
        Assert.Equal(id, projected.CorrelationId);
        Assert.False(source.CanAppend);
        Assert.Empty(await ((IKnOwlIdentityAuditSource)source).ReadRecentAsync(100));
        Assert.DoesNotContain("private-note", System.Text.Json.JsonSerializer.Serialize(projected));
        Assert.Single(await store.GetRecentAsync());
    }

    /// <summary>Sign-in evidence stays in the identity stream with its retained correlation and no raw metadata.</summary>
    [Fact]
    public async Task IdentityEvidenceRemainsSeparateAndSanitized()
    {
        var store = new WolfAuthInMemoryPersistenceStore();
        var correlation = Guid.NewGuid();
        await store.AppendAsync(new() { Action = WolfAuthAuditAction.SignInSucceeded, SubjectId = new("actor"),
            Message = "private-message", Metadata = new Dictionary<string, string> { ["correlationId"] = correlation.ToString("N"), ["token"] = "private-token" } });
        var source = new KnOwlWolfAuthAuditSource(store);
        Assert.Empty(await source.ReadRecentAsync(100));
        var projected = Assert.Single(await ((IKnOwlIdentityAuditSource)source).ReadRecentAsync(100));
        Assert.Equal(correlation, projected.CorrelationId);
        Assert.Equal("actor", projected.ActorId);
        var json = System.Text.Json.JsonSerializer.Serialize(projected);
        Assert.DoesNotContain("private-token", json);
        Assert.DoesNotContain("private-message", json);
    }

    /// <summary>Unrelated products and invalid ownership roots are excluded from KnOwl operation evidence.</summary>
    [Theory]
    [InlineData("other/event/123")]
    [InlineData("knowl/event/not-a-guid")]
    [InlineData("knowl/unresolved/00000000000000000000000000000000")]
    public async Task ForeignOwnershipEvidenceIsExcluded(string root)
    {
        var store = new WolfAuthInMemoryPersistenceStore();
        await store.AppendAsync(new() { Action = WolfAuthAuditAction.ResourceOwnershipCreated,
            Metadata = new Dictionary<string, string> { ["resourceKey"] = root } });
        Assert.Empty(await new KnOwlWolfAuthAuditSource(store).ReadRecentAsync(100));
    }

    /// <summary>An identity event without retained correlation is never given a fabricated request relationship.</summary>
    [Fact]
    public async Task MissingIdentityCorrelationDoesNotInventARelationship()
    {
        var store = new WolfAuthInMemoryPersistenceStore();
        await store.AppendAsync(new() { Action = WolfAuthAuditAction.SessionEnded, SubjectId = new("actor") });
        Assert.Empty(await ((IKnOwlIdentityAuditSource)new KnOwlWolfAuthAuditSource(store)).ReadRecentAsync(100));
    }

    private sealed class Actors : IWolfAuthCurrentSubjectAccessor
    {
        public ValueTask<WolfAuthSubject?> GetCurrentSubjectAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<WolfAuthSubject?>(new() { SubjectId = new("verified-actor"), Provider = "host", ExternalUserId = "verified-actor" });
    }
}
