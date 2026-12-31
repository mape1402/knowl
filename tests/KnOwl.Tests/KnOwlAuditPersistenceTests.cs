using System.Security.Claims;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Auditing;
using KnOwl.Contracts.Authorization;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using KnOwl.Documentation;
using KnOwl.Documentation.Storage.EntityFramework;
using KnOwl.Documentation.Storage.EntityFramework.Data;
using KnOwl.Runtime.Api;
using KnOwl.Runtime.Core;
using KnOwl.Runtime.Storage.EntityFramework;
using KnOwl.Runtime.Storage.EntityFramework.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using EventDefinition = KnOwl.ControlPlane.Design.Core.EventDefinition;

namespace KnOwl.Tests;

/// <summary>Exercises persisted product evidence, failed saves, shared host scopes and denied HTTP boundaries.</summary>
public sealed class KnOwlAuditPersistenceTests
{
    /// <summary>Every SQL Server sample snapshot includes its additive audit table and matches the actual context model.</summary>
    [Theory]
    [InlineData("control-plane")]
    [InlineData("documentation")]
    [InlineData("runtime")]
    public void SampleMigrationsMatchTheAuditModel(string module)
    {
        using DbContext database = module switch
        {
            "control-plane" => new KnOwl.ControlPlaneHost.Sample.Configuration.KnOwlDbContextFactory().CreateDbContext([]),
            "documentation" => new KnOwl.ControlPlaneHost.Sample.Configuration.KnOwlDocumentationDbContextFactory().CreateDbContext([]),
            _ => new KnOwl.RuntimeHost.Configuration.KnOwlRuntimeDbContextFactory().CreateDbContext([])
        };
        Assert.False(database.Database.HasPendingModelChanges());
    }

    /// <summary>A real actor and exact version/root survive persistence together with the product change.</summary>
    [Fact]
    public async Task EventVersionCreationRetainsTrustedIdentityAndReferences()
    {
        var audit = Context();
        await using var database = ControlPlane(audit);
        var definition = new EventDefinition { Name = "Event", Key = "event" };
        var version = new EventVersion { EventDefinitionId = definition.Id, VersionNumber = "1.0.0", PayloadSchemaJson = "{secret-body}" };
        database.AddRange(definition, version);
        await database.SaveChangesAsync();
        var entry = Assert.Single(await database.ControlPlaneOperationAudits.Where(item => item.ResourceType == "event-version").ToArrayAsync());
        Assert.Equal("trusted-actor", entry.ActorId);
        Assert.Equal(audit.CorrelationId, entry.CorrelationId);
        Assert.Equal("create", entry.Action);
        Assert.Equal(version.Id.ToString("N"), entry.VersionId);
        Assert.Equal(Root(definition.Id), entry.ResourceKey);
        Assert.Equal("succeeded", entry.Result);
        Assert.DoesNotContain("secret-body", System.Text.Json.JsonSerializer.Serialize(entry));
    }

    /// <summary>Lifecycle capture preserves the existing optimistic version revision behavior.</summary>
    [Theory]
    [InlineData(ContractVersionStatus.InReview, "submit")]
    [InlineData(ContractVersionStatus.Approved, "approve")]
    [InlineData(ContractVersionStatus.Deployed, "apply")]
    public async Task VersionLifecycleRecordsItsAction(ContractVersionStatus status, string action)
    {
        await using var database = ControlPlane(Context());
        var version = new EventVersion { EventDefinitionId = Guid.NewGuid(), VersionNumber = "1.0.0" };
        database.EventVersions.Add(version);
        await database.SaveChangesAsync();
        version.Status = status;
        await database.SaveChangesAsync();
        Assert.Equal(1, version.Revision);
        Assert.Single(await database.ControlPlaneOperationAudits.Where(item => item.Action == action).ToArrayAsync());
    }

    /// <summary>A named promotion scope records promotion rather than mistaking it for a generic edit.</summary>
    [Fact]
    public async Task PromotionScopeFlowsIntoPersistence()
    {
        var context = Context();
        await using var database = ControlPlane(context);
        using (context.BeginOperation("promote"))
        {
            database.Events.Add(new() { Key = "promoted", Name = "Promoted" });
            await database.SaveChangesAsync();
        }
        Assert.Equal("promote", Assert.Single(await database.ControlPlaneOperationAudits.ToArrayAsync()).Action);
        Assert.Null(context.CurrentAction);
    }

    /// <summary>Review decisions retain the reviewed version and owning contract without storing review contents.</summary>
    [Theory]
    [InlineData(ContractReviewDecision.Approved, "approve")]
    [InlineData(ContractReviewDecision.Rejected, "reject")]
    public async Task ReviewDecisionIsAudited(ContractReviewDecision decision, string action)
    {
        await using var database = ControlPlane(Context());
        var review = new ContractReview { Kind = ContractArtifactType.Event, DefinitionId = Guid.NewGuid(), VersionId = Guid.NewGuid() };
        database.Add(review);
        await database.SaveChangesAsync();
        review.Decision = decision;
        await database.SaveChangesAsync();
        var entry = Assert.Single(await database.ControlPlaneOperationAudits.Where(item => item.Action == action).ToArrayAsync());
        Assert.Equal(Root(review.DefinitionId), entry.ResourceKey);
        Assert.Equal(review.VersionId.ToString("N"), entry.VersionId);
    }

    /// <summary>A failed database commit discards generated successes, while a later retry records one actual success.</summary>
    [Fact]
    public async Task FailedSaveCannotRetainSuccessEvidence()
    {
        var failure = new FailSave();
        var options = new DbContextOptionsBuilder<KnOwlDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString())
            .AddInterceptors(failure).Options;
        await using var database = new KnOwlDbContext(options, Context());
        database.Events.Add(new() { Name = "Event", Key = "event" });
        await Assert.ThrowsAsync<InvalidOperationException>(() => database.SaveChangesAsync());
        Assert.Empty(database.ChangeTracker.Entries<KnOwlOperationAuditEntry>());
        Assert.Empty(await database.ControlPlaneOperationAudits.ToArrayAsync());
        failure.Enabled = false;
        await database.SaveChangesAsync();
        Assert.Single(await database.ControlPlaneOperationAudits.ToArrayAsync());
    }

    /// <summary>Persisted evidence cannot be edited or deleted through the product context.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PersistedEvidenceIsAppendOnly(bool delete)
    {
        await using var database = ControlPlane(Context());
        database.Events.Add(new() { Name = "Event", Key = "event" });
        await database.SaveChangesAsync();
        var audit = Assert.Single(await database.ControlPlaneOperationAudits.ToArrayAsync());
        if (delete) database.Remove(audit); else audit.ActorId = "replacement";
        await Assert.ThrowsAsync<InvalidOperationException>(() => database.SaveChangesAsync());
    }

    /// <summary>Documentation evidence resolves the current owning space through page/version relationships.</summary>
    [Fact]
    public async Task DocumentationPublishRetainsSpaceAndVersion()
    {
        var options = new DbContextOptionsBuilder<KnOwlDocumentationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var database = new KnOwlDocumentationDbContext(options, Context());
        var space = new DocumentationSpace { Key = "space", Name = "Space" };
        var topic = new DocumentationTopic { SpaceId = space.Id, Key = "topic", Name = "Topic" };
        var page = new DocumentationPage { TopicId = topic.Id, Key = "page", Title = "Page" };
        var version = new DocumentationPageVersion { PageId = page.Id, VersionNumber = "1.0.0" };
        database.AddRange(space, topic, page, version);
        await database.SaveChangesAsync();
        version.Status = DocPageVersionStatus.Published;
        await database.SaveChangesAsync();
        var entry = Assert.Single(await database.DocumentationOperationAudits.Where(item => item.Action == "publish").ToArrayAsync());
        Assert.Equal(new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.DocumentationSpace, space.Id), entry.ResourceKey);
        Assert.Equal(version.Id.ToString("N"), entry.VersionId);
    }

    /// <summary>Runtime activation retains source artifact/version identifiers and the same trusted host actor.</summary>
    [Fact]
    public async Task RuntimeApplyRetainsArtifactReferences()
    {
        var options = new DbContextOptionsBuilder<KnOwlRuntimeDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var database = new KnOwlRuntimeDbContext(options, Context());
        var artifact = new RuntimeContractArtifact { ArtifactType = ContractArtifactType.Event, DefinitionId = Guid.NewGuid(),
            VersionId = Guid.NewGuid(), SourceArtifactId = Guid.NewGuid(), Name = "Event", ContractKey = "event", VersionNumber = "1.0.0" };
        database.RuntimeContractArtifacts.Add(artifact);
        await database.SaveChangesAsync();
        var entry = Assert.Single(await database.RuntimeOperationAudits.ToArrayAsync());
        Assert.Equal("apply", entry.Action);
        Assert.Equal(artifact.SourceArtifactId.ToString("N"), entry.ArtifactId);
        Assert.Equal(artifact.VersionId.ToString("N"), entry.VersionId);
        Assert.Equal(Root(artifact.DefinitionId), entry.ResourceKey);
    }

    /// <summary>One host aggregates its three persistent partitions and shares one explicitly initialized actor.</summary>
    [Fact]
    public async Task CoHostedPartitionsShareTheTrustedScope()
    {
        var services = new ServiceCollection();
        services.AddKnOwlControlPlaneStorageEntityFramework(options => options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddKnOwlDocumentationStorageEntityFramework(options => options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddKnOwlRuntimeStorageEntityFramework(options => options.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<KnOwlAuditContext>().Initialize("cohost-actor");
        var control = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var docs = scope.ServiceProvider.GetRequiredService<KnOwlDocumentationDbContext>();
        var runtime = scope.ServiceProvider.GetRequiredService<KnOwlRuntimeDbContext>();
        control.Events.Add(new() { Name = "Event", Key = "event" });
        docs.Spaces.Add(new() { Name = "Space", Key = "space" });
        runtime.RuntimeDesignNodes.Add(new() { Name = "Node", Key = "node" });
        await control.SaveChangesAsync(); await docs.SaveChangesAsync(); await runtime.SaveChangesAsync();
        var evidence = await scope.ServiceProvider.GetRequiredService<IKnOwlOperationAuditStore>().ReadRecentAsync(100);
        Assert.Equal(3, evidence.Count);
        Assert.All(evidence, entry => Assert.Equal("cohost-actor", entry.ActorId));
    }

    /// <summary>Denied evidence is saved independently without committing pending product mutations.</summary>
    [Fact]
    public async Task FailureWriterDoesNotSavePendingBusinessState()
    {
        var name = Guid.NewGuid().ToString();
        var services = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(options => options.UseInMemoryDatabase(name));
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        database.Events.Add(new() { Name = "Uncommitted", Key = "uncommitted" });
        var writer = scope.ServiceProvider.GetRequiredService<KnOwlOperationAuditWriter>();
        await writer.RecordAsync(new("edit", "event", Guid.NewGuid().ToString("N"), "knowl.events.read"), "denied");
        await using var check = new KnOwlDbContext(new DbContextOptionsBuilder<KnOwlDbContext>().UseInMemoryDatabase(name).Options);
        Assert.Empty(await check.Events.ToArrayAsync());
        Assert.Equal("denied", Assert.Single(await check.ControlPlaneOperationAudits.ToArrayAsync()).Result);
    }

    /// <summary>API denials retain the verified actor and incoming GUID without calling the handler.</summary>
    [Theory]
    [InlineData("apply", "apply")]
    [InlineData("submit", "abort")]
    public async Task ApiDenialUsesVerifiedActorAndCorrelation(string capability, string action)
    {
        var audit = new KnOwlAuditContext();
        var partition = new KnOwlInMemoryOperationAuditPartition();
        var boundary = new KnOwlAuditBoundary(audit, new(partition, audit));
        var http = new DefaultHttpContext();
        var correlation = Guid.NewGuid();
        http.Request.Headers["X-Correlation-ID"] = correlation.ToString();
        http.SetEndpoint(new Endpoint(_ => Task.CompletedTask,
            new EndpointMetadataCollection(new KnOwlOperationRequirement("knowl.contract-versions." + capability)
                .WithAuditAction(_ => action).WithResource(_ => "knowl/event/" + Guid.NewGuid().ToString("N"))), "operation"));
        var filter = new KnOwlRuntimeAuthorizationFilter([boundary], new Deny());
        await filter.InvokeAsync(new DefaultEndpointFilterInvocationContext(http), _ => throw new InvalidOperationException("Should not run"));
        var entry = Assert.Single(await partition.ReadRecentAsync(10));
        Assert.Equal("verified-actor", entry.ActorId);
        Assert.Equal(correlation, entry.CorrelationId);
        Assert.Equal("denied", entry.Result);
        Assert.Equal(action, entry.Action);
    }

    private KnOwlAuditContext Context()
    {
        var context = new KnOwlAuditContext(); context.Initialize("trusted-actor"); return context;
    }

    private KnOwlDbContext ControlPlane(KnOwlAuditContext context) => new(
        new DbContextOptionsBuilder<KnOwlDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, context);

    private string Root(Guid id) => new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.EventDefinition, id);

    private sealed class Deny : IKnOwlAuthorizer
    {
        public ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new KnOwlAuthorizationDecision { IsAllowed = false, Reason = "denied", ActorId = "verified-actor" });
    }

    private sealed class FailSave : SaveChangesInterceptor
    {
        internal bool Enabled { get; set; } = true;
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
            => Enabled ? throw new InvalidOperationException("Simulated write failure") : ValueTask.FromResult(result);
    }
}
