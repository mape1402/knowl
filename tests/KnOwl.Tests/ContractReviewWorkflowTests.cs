using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Design.Storage;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

/// <summary>Specifies the submitted snapshot, decision and explicit application contract.</summary>
public sealed class ContractReviewWorkflowTests
{
    [Fact]
    public async Task RequestFreezesDraftWithoutCreatingArtifact()
    {
        using var host = CreateHost(); var id = await Seed(host);
        var review = await Request(host, id);
        using var scope = host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        Assert.Equal(ContractVersionStatus.InReview, (await db.EventVersions.FindAsync(id))!.Status);
        Assert.Empty(db.ContractArtifacts); Assert.Equal(ContractReviewDecision.Pending, review.Decision);
        Assert.Equal(ContractReviewApplication.Pending, review.Application);
    }

    [Fact]
    public async Task RequestAfterVersionPageReadDoesNotAttachDuplicateVersions()
    {
        using var host = CreateHost(); var id = await Seed(host);
        using var scope = host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var version = await db.EventVersions.AsNoTracking().FirstAsync(x => x.Id == id);
        var source = await scope.ServiceProvider.GetRequiredService<IEventRepository>().GetById(version.EventDefinitionId, true);
        Assert.Single(source!.Versions);
        var review = await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
            .Request(ContractArtifactType.Event, id, ContractReviewOperation.Publish, "author");
        Assert.Equal(id, review.VersionId);
    }

    [Fact]
    public async Task LifecycleReviewsPreservePublishedArtifactAndStopAtControlPlane()
    {
        using var host = CreateHost(); var published = await Act(host, await Act(host, await Request(host, await Seed(host)), "approve"), "apply");
        foreach (var operation in new[] { ContractReviewOperation.Deprecate, ContractReviewOperation.Archive })
        {
            ContractReview request;
            using (var scope = host.CreateScope()) request = await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
                .Request(ContractArtifactType.Event, published.VersionId, operation, "author");
            var result = await Act(host, await Act(host, request, "approve"), "apply");
            Assert.Equal(published.ResultArtifactId, result.ResultArtifactId);
        }
        using var verify = host.CreateScope(); var db = verify.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        Assert.Equal(ContractVersionStatus.Archived, (await db.EventVersions.FindAsync(published.VersionId))!.Status);
        Assert.Single(db.ContractArtifacts); Assert.Empty(db.ContractReleases); Assert.Empty(db.ContractReleaseTargets);
    }

    [Fact]
    public async Task ReviewHistoryUsesSubmittedMetadataAfterDefinitionChanges()
    {
        using var host = CreateHost(); var review = await Request(host, await Seed(host));
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var definition = (await db.Events.FindAsync(review.DefinitionId))!;
            definition.Name = "Renamed later"; definition.IsActive = false; await db.SaveChangesAsync();
        }
        using var verify = host.CreateScope(); var stored = await verify.ServiceProvider.GetRequiredService<IContractReviewService>().Get(review.Id);
        Assert.Equal("Registered", stored!.Name); Assert.Equal(review.PayloadSchemaJson, stored.PayloadSchemaJson);
    }

    [Fact]
    public async Task CatalogFiltersFullSetBeforePagingAndKeepsStableHistory()
    {
        using var host = CreateHost();
        for (var i = 0; i < 24; i++) await Act(host, await Request(host, await Seed(host)), "abort");
        using var scope = host.CreateScope(); var service = scope.ServiceProvider.GetRequiredService<IContractReviewService>();
        var first = await service.Query(new(Search: "REGISTERED", Application: ContractReviewApplication.Aborted, Page: 1, PageSize: 10));
        var third = await service.Query(new(Search: "registered", Application: ContractReviewApplication.Aborted, Page: 3, PageSize: 10));
        Assert.Equal(24, first.Total); Assert.Equal(10, first.Items.Count); Assert.Equal(4, third.Items.Count);
        Assert.Empty(first.Items.Select(x => x.Id).Intersect(third.Items.Select(x => x.Id)));
        Assert.Empty((await service.Query(new(Search: "missing"))).Items);
    }

    [Fact]
    public async Task ApprovalDoesNotPublish()
    {
        using var host = CreateHost(); var review = await Request(host, await Seed(host));
        var approved = await Act(host, review, "approve");
        using var scope = host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        Assert.Equal(ContractVersionStatus.Approved, (await db.EventVersions.FindAsync(review.VersionId))!.Status);
        Assert.Equal(ContractReviewApplication.Pending, approved.Application); Assert.Empty(db.ContractArtifacts);
    }

    [Fact]
    public async Task RequestRefusesDisabledTransactionsBeforeChangingStoredState()
    {
        using var host = CreateHost(); var id = await Seed(host);
        using var scope = host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        db.Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
        await Assert.ThrowsAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IContractReviewService>()
            .Request(ContractArtifactType.Event, id, ContractReviewOperation.Publish, "author"));
        Assert.Empty(db.ContractReviews); Assert.Equal(ContractVersionStatus.Draft, (await db.EventVersions.FindAsync(id))!.Status);
    }

    [Fact]
    public async Task TamperedSubmittedSnapshotCannotBeApproved()
    {
        using var host = CreateHost(); var review = await Request(host, await Seed(host));
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var stored = (await db.ContractReviews.FindAsync(review.Id))!;
            stored.Description = "Changed outside the workflow"; await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => Act(host, review, "approve"));
    }

    [Fact]
    public async Task ApplyPublishesExactSnapshotAndAssignedVersion()
    {
        using var host = CreateHost(); var review = await Act(host, await Request(host, await Seed(host)), "approve");
        var applied = await Act(host, review, "apply");
        using var scope = host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var artifact = Assert.Single(db.ContractArtifacts);
        Assert.Equal(review.PayloadSchemaJson, artifact.PayloadSchemaJson); Assert.Equal("3.2.1", artifact.VersionNumber);
        Assert.Equal(review.ContentHash, artifact.ContentHash); Assert.Equal(artifact.Id, applied.ResultArtifactId);
        Assert.Equal(ContractReviewApplication.Applied, applied.Application);
        Assert.Null((await db.EventVersions.FindAsync(review.VersionId))!.ActiveReviewId);
    }

    [Fact]
    public async Task RejectRestoresDraftAndKeepsDecisionReason()
    {
        using var host = CreateHost(); var rejected = await Act(host, await Request(host, await Seed(host)), "reject", "Needs revision");
        using var scope = host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        Assert.Equal(ContractVersionStatus.Draft, (await db.EventVersions.FindAsync(rejected.VersionId))!.Status);
        Assert.Equal("Needs revision", rejected.DecisionReason); Assert.Equal(ContractReviewDecision.Rejected, rejected.Decision);
    }

    [Fact]
    public async Task AbortAfterApprovalPreservesDecision()
    {
        using var host = CreateHost(); var approved = await Act(host, await Request(host, await Seed(host)), "approve");
        var aborted = await Act(host, approved, "abort", "Rework");
        Assert.Equal(ContractReviewDecision.Approved, aborted.Decision); Assert.Equal(ContractReviewApplication.Aborted, aborted.Application);
        Assert.Equal("Rework", aborted.AbortReason); Assert.Equal("reviewer", aborted.DecidedBy);
    }

    [Fact]
    public async Task ResubmissionRetainsPreviousAttempt()
    {
        using var host = CreateHost(); var first = await Act(host, await Request(host, await Seed(host)), "abort");
        var second = await Request(host, first.VersionId);
        using var scope = host.CreateScope(); var service = scope.ServiceProvider.GetRequiredService<IContractReviewService>();
        var history = await service.Query(new(VersionId: first.VersionId));
        Assert.Equal(2, history.Total); Assert.NotEqual(first.Id, second.Id);
        Assert.Contains(history.Items, x => x.Id == first.Id && x.Application == ContractReviewApplication.Aborted);
    }

    [Fact]
    public async Task DuplicateRequestCannotReplaceActiveReservation()
    {
        using var host = CreateHost(); var first = await Request(host, await Seed(host));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Request(host, first.VersionId));
    }

    [Fact]
    public async Task StaleDecisionIsRejected()
    {
        using var host = CreateHost(); var first = await Request(host, await Seed(host));
        await Act(host, first, "approve");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Act(host, first, "reject"));
    }

    [Fact]
    public async Task PendingDecisionCannotApply()
    {
        using var host = CreateHost(); var first = await Request(host, await Seed(host));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Act(host, first, "apply"));
    }

    [Fact]
    public async Task AppliedReviewCannotPublishAgain()
    {
        using var host = CreateHost(); var applied = await Act(host, await Act(host, await Request(host, await Seed(host)), "approve"), "apply");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Act(host, applied, "apply"));
    }

    [Fact]
    public async Task LegacyApprovalBecomesNewPendingSubmissionWithoutInventedDecision()
    {
        using var host = CreateHost(); var review = await Request(host, await Seed(host, ContractVersionStatus.Approved));
        Assert.Equal("LegacyApprovedResubmission", review.Provenance); Assert.Null(review.DecidedBy);
        Assert.Equal(ContractReviewDecision.Pending, review.Decision);
    }

    [Fact]
    public async Task ExplicitApplyActivatesMatchingLegacyApprovedArtifactWithoutReplacingIt()
    {
        using var host = CreateHost(); var id = await Seed(host, ContractVersionStatus.Approved);
        Guid artifactId; var originalCreated = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var version = (await db.EventVersions.FindAsync(id))!;
            var artifact = new ContractArtifact { ArtifactType = ContractArtifactType.Event, DefinitionId = version.EventDefinitionId,
                VersionId = id, ContractKey = "registered", Name = "Original name", VersionNumber = "3.2.1",
                PayloadSchemaJson = "{}", SourceStatus = "Approved", CreatedAtUtc = originalCreated };
            artifact.ContentHash = new KnOwl.ControlPlane.Application.Distribution.Artifacts.ContractArtifactFingerprint().Compute(artifact);
            artifactId = artifact.Id; db.ContractArtifacts.Add(artifact); await db.SaveChangesAsync();
        }
        var request = await Request(host, id);
        Assert.Null(request.DecidedBy);
        var applied = await Act(host, await Act(host, request, "approve"), "apply");
        using var verify = host.CreateScope(); var stored = Assert.Single(verify.ServiceProvider.GetRequiredService<KnOwlDbContext>().ContractArtifacts);
        Assert.Equal(artifactId, stored.Id); Assert.Equal("Deployed", stored.SourceStatus);
        Assert.Equal(originalCreated, stored.CreatedAtUtc); Assert.Equal("Original name", stored.Name);
        Assert.Equal(request.ContentHash, stored.ContentHash); Assert.Contains("Approved", applied.ApplicationNote);
    }

    [Fact]
    public async Task DraftEditWithOldRevisionCannotOverwriteReservation()
    {
        using var host = CreateHost(); var id = await Seed(host);
        using var staleScope = host.CreateScope(); var stale = staleScope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var version = (await stale.EventVersions.FindAsync(id))!;
        await Request(host, id); version.PayloadSchemaJson = "{\"type\":\"string\"}";
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{\"type\":\"string\"}")]
    public async Task CommandRequestAndOptionalReplyProduceOneArtifact(string? reply)
    {
        using var host = CreateHost(); Guid id;
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var parent = new CommandDefinition { Name = "Submit", Key = "submit" };
            var version = new CommandVersion { CommandDefinitionId = parent.Id, VersionNumber = "1.0.0", PayloadSchemaJson = "{}", ReplyPayloadSchemaJson = reply };
            id = version.Id; db.Commands.Add(parent); db.CommandVersions.Add(version); await db.SaveChangesAsync();
        }
        ContractReview review;
        using (var scope = host.CreateScope()) review = await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
            .Request(ContractArtifactType.Command, id, ContractReviewOperation.Publish, "author");
        await Act(host, await Act(host, review, "approve"), "apply");
        using var verify = host.CreateScope(); var artifact = Assert.Single(verify.ServiceProvider.GetRequiredService<KnOwlDbContext>().ContractArtifacts);
        Assert.Equal(ContractArtifactType.Command, artifact.ArtifactType); Assert.Equal(review.PayloadSchemaJson, artifact.PayloadSchemaJson);
    }

    [Theory]
    [InlineData(ContractArtifactType.Event)]
    [InlineData(ContractArtifactType.Command)]
    public async Task UnnumberedDraftIsNumberedOnlyByExplicitDeployment(ContractArtifactType kind)
    {
        using var host = CreateHost();
        var id = await SeedUnnumbered(host, kind);
        ContractReview review;
        using (var scope = host.CreateScope()) review = await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
            .Request(kind, id, ContractReviewOperation.Publish, "author");
        var approved = await Act(host, review, "approve");
        Assert.Equal(string.Empty, approved.VersionNumber);
        using (var scope = host.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IContractReviewService>();
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.Act(approved.Id, approved.Revision, "apply", "deployer"));
        }
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            Assert.Empty(db.ContractArtifacts);
            Assert.Equal(ContractReviewApplication.Pending, (await db.ContractReviews.FindAsync(review.Id))!.Application);
        }
        ContractReview applied;
        using (var scope = host.CreateScope()) applied = await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
            .Act(approved.Id, approved.Revision, "apply", "deployer", deploymentVersion: "2.1.0");
        using var verify = host.CreateScope(); var stored = verify.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var artifact = Assert.Single(stored.ContractArtifacts);
        Assert.Equal("2.1.0", artifact.VersionNumber);
        Assert.Equal(kind == ContractArtifactType.Event ? (await stored.EventVersions.FindAsync(id))!.VersionNumber :
            (await stored.CommandVersions.FindAsync(id))!.VersionNumber, artifact.VersionNumber);
        Assert.Equal(review.PayloadSchemaJson, artifact.PayloadSchemaJson);
        Assert.Equal(review.Fingerprint, applied.Fingerprint);
        Assert.Equal(string.Empty, applied.VersionNumber);
        Assert.Equal(ContractReviewApplication.Applied, applied.Application);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("01.2.3")]
    [InlineData("1.2.3-beta")]
    [InlineData("999999999999.1.1")]
    public async Task InvalidDeploymentNumberDoesNotCloseReview(string number)
    {
        using var host = CreateHost();
        var approved = await Act(host, await Request(host, await SeedUnnumbered(host, ContractArtifactType.Event)), "approve");
        using (var scope = host.CreateScope()) await Assert.ThrowsAsync<InvalidOperationException>(() => scope.ServiceProvider
            .GetRequiredService<IContractReviewService>().Act(approved.Id, approved.Revision, "apply", "deployer", deploymentVersion: number));
        using var verify = host.CreateScope(); var db = verify.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        Assert.Empty(db.ContractArtifacts);
        Assert.Equal(string.Empty, (await db.EventVersions.FindAsync(approved.VersionId))!.VersionNumber);
        Assert.Equal(ContractReviewApplication.Pending, (await db.ContractReviews.FindAsync(approved.Id))!.Application);
    }

    private static async Task<Guid> SeedUnnumbered(ServiceProvider host, ContractArtifactType kind)
    {
        using var scope = host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        if (kind == ContractArtifactType.Event)
        {
            var parent = new EventDefinition { Key = "draft-event", Name = "Draft event" };
            var version = new EventVersion { EventDefinitionId = parent.Id, PayloadSchemaJson = "{}" };
            db.Events.Add(parent); db.EventVersions.Add(version); await db.SaveChangesAsync(); return version.Id;
        }
        var command = new CommandDefinition { Key = "draft-command", Name = "Draft command" };
        var draft = new CommandVersion { CommandDefinitionId = command.Id, PayloadSchemaJson = "{}" };
        db.Commands.Add(command); db.CommandVersions.Add(draft); await db.SaveChangesAsync(); return draft.Id;
    }

    private static ServiceProvider CreateHost()
    {
        var services = new ServiceCollection(); var name = Guid.NewGuid().ToString();
        services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(name));
        services.AddKnOwlControlPlaneApplication(); return services.BuildServiceProvider();
    }
    private static async Task<Guid> Seed(ServiceProvider host, ContractVersionStatus status = ContractVersionStatus.Draft)
    {
        using var scope = host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var definition = new EventDefinition { Name = "Registered", Key = "registered" };
        var version = new EventVersion { EventDefinitionId = definition.Id, VersionNumber = "3.2.1", PayloadSchemaJson = "{}", Status = status };
        db.Events.Add(definition); db.EventVersions.Add(version); await db.SaveChangesAsync(); return version.Id;
    }
    private static async Task<ContractReview> Request(ServiceProvider host, Guid versionId)
    {
        using var scope = host.CreateScope(); return await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
            .Request(ContractArtifactType.Event, versionId, ContractReviewOperation.Publish, "author");
    }
    private static async Task<ContractReview> Act(ServiceProvider host, ContractReview review, string action, string? reason = null)
    {
        using var scope = host.CreateScope(); return await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
            .Act(review.Id, review.Revision, action, "reviewer", reason);
    }
}
