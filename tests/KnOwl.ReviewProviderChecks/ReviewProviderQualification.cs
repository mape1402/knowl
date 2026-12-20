using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Design.Storage;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.ReviewProviderChecks;

/// <summary>Exercises real shared KnOwl storage without deleting databases or unrelated records.</summary>
public sealed class ReviewProviderQualification
{
    public async Task Run(string[] args)
    {
        var provider = args[0];
        var connection = Environment.GetEnvironmentVariable("KNOWL_REVIEW_CHECK_CONNECTION")
            ?? throw new InvalidOperationException("A protected provider-check connection is required.");
        var environment = Environment.GetEnvironmentVariable("KNOWL_TEST_ENVIRONMENT")
            ?? throw new InvalidOperationException("Select dev or qa before running provider checks.");
        // Provider qualification runs on the workstation for both shared environments.
        new ProviderCheckStorageGuard().Validate(provider, connection, environment);
        var services = new ServiceCollection();
        services.AddKnOwlControlPlaneStorageEntityFramework(options =>
        {
            if (provider == "sql") options.UseSqlServer(connection);
            else if (provider == "mongo") options.UseMongoDB(connection, "KnOwl");
            else throw new InvalidOperationException("Expected sql or mongo.");
        });
        services.AddKnOwlControlPlaneApplication();
        await using var host = services.BuildServiceProvider();
        if (args.Length == 2 && args[1] == "visual-fixtures")
        {
            await new VisualQualificationFixtures(host.GetRequiredService<IServiceScopeFactory>()).Create(provider);
            return;
        }
        var run = $"ec61-{provider}-{Guid.NewGuid():N}";
        var id = await Seed(host, run);
        var review = await Request(host, id);
        await ExpectFailure(() => Request(host, id));
        Require((await Artifacts(host, id)).Count == 0, "Request must not publish.");
        var approved = await Act(host, review, "approve");
        await ExpectFailure(() => Act(host, review, "reject"));
        Require((await Artifacts(host, id)).Count == 0, "Approval must not publish.");
        var applied = await Act(host, approved, "apply");
        var artifacts = await Artifacts(host, id);
        Require(artifacts.Count == 1 && artifacts[0].ContentHash == applied.ContentHash, "Apply must publish the exact snapshot once.");
        await ExpectFailure(() => Act(host, applied, "apply"));

        var legacyId = await Seed(host, run + "-legacy-approved", ContractVersionStatus.Approved);
        Guid legacyArtifactId;
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var legacyVersion = await db.EventVersions.FirstAsync(x => x.Id == legacyId);
            var artifact = new ContractArtifact { ArtifactType = ContractArtifactType.Event, DefinitionId = legacyVersion.EventDefinitionId,
                VersionId = legacyId, ContractKey = run + "-legacy-approved", Name = "Legacy presentation",
                VersionNumber = "1.0.0", PayloadSchemaJson = "{}", SourceStatus = "Approved" };
            artifact.ContentHash = scope.ServiceProvider.GetRequiredService<KnOwl.ControlPlane.Application.Distribution.Artifacts.ContractArtifactFingerprint>().Compute(artifact);
            legacyArtifactId = artifact.Id; db.ContractArtifacts.Add(artifact); await db.SaveChangesAsync();
        }
        var recovered = await Act(host, await Act(host, await Request(host, legacyId), "approve"), "apply");
        var legacyArtifacts = await Artifacts(host, legacyId);
        Require(legacyArtifacts.Count == 1 && legacyArtifacts[0].Id == legacyArtifactId && legacyArtifacts[0].SourceStatus == "Deployed" &&
            legacyArtifacts[0].Name == "Legacy presentation" && recovered.ApplicationNote?.Contains("Approved", StringComparison.Ordinal) == true,
            "Legacy Approved artifact activation must preserve identity and record explicit provenance.");

        var decisionId = await Seed(host, run + "-decision-race");
        var undecided = await Request(host, decisionId);
        var decisions = await Task.WhenAll(TryAct(host, undecided, "approve"), TryAct(host, undecided, "reject"));
        Require(decisions.Count(x => x) == 1, "Competing decisions must have one winner.");

        var applicationId = await Seed(host, run + "-apply-abort-race");
        var ready = await Act(host, await Request(host, applicationId), "approve");
        var applications = await Task.WhenAll(TryAct(host, ready, "apply"), TryAct(host, ready, "abort"));
        Require(applications.Count(x => x) == 1, "Apply versus abort must have one winner.");
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var closed = await db.ContractReviews.AsNoTracking().FirstAsync(x => x.Id == ready.Id);
            var source = await db.EventVersions.AsNoTracking().FirstAsync(x => x.Id == applicationId);
            var count = await db.ContractArtifacts.CountAsync(x => x.VersionId == applicationId);
            Require(closed.Application == ContractReviewApplication.Applied
                ? count == 1 && source.Status == ContractVersionStatus.Deployed
                : count == 0 && source.Status == ContractVersionStatus.Draft, "Apply/abort race leaked an inconsistent result.");
        }

        Guid commandId;
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var command = new CommandDefinition { Name = run + " Command", Key = run + "-command" };
            var version = new CommandVersion { CommandDefinitionId = command.Id, VersionNumber = "2.3.4",
                PayloadSchemaJson = "{\"type\":\"object\",\"properties\":{\"value\":{\"$ref\":\"#/$defs/text\"}},\"$defs\":{\"text\":{\"type\":\"string\"}}}",
                ReplyPayloadSchemaJson = "{\"type\":\"string\"}" };
            commandId = version.Id; db.Commands.Add(command); db.CommandVersions.Add(version); await db.SaveChangesAsync();
        }
        var commandReview = await Request(host, commandId, ContractArtifactType.Command);
        var aborted = await Act(host, await Act(host, commandReview, "approve"), "abort");
        Require(aborted.Decision == ContractReviewDecision.Approved && aborted.Application == ContractReviewApplication.Aborted,
            "Approved abort must retain its decision.");
        var resubmitted = await Request(host, commandId, ContractArtifactType.Command);
        Require(resubmitted.Id != aborted.Id, "Resubmission must retain the previous attempt.");
        var commandPublished = await Act(host, await Act(host, resubmitted, "approve"), "apply");
        foreach (var operation in new[] { ContractReviewOperation.Deprecate, ContractReviewOperation.Archive })
        {
            var lifecycle = await Request(host, commandId, ContractArtifactType.Command, operation);
            var outcome = await Act(host, await Act(host, lifecycle, "approve"), "apply");
            Require(outcome.ResultArtifactId == commandPublished.ResultArtifactId, "Lifecycle review must preserve the published artifact.");
        }
        var commandArtifacts = await Artifacts(host, commandId);
        Require(commandArtifacts.Count == 1 && commandArtifacts[0].ArtifactType == ContractArtifactType.Command &&
            commandArtifacts[0].VersionNumber == "2.3.4" && CommandArtifactPayloadDocument.Read(commandArtifacts[0].PayloadSchemaJson).ReplyPayloadSchemaJson is not null,
            "Command publication must retain one assigned-version artifact with its reply.");

        var raceId = await Seed(host, run + "-request-race");
        // Both callers load the same source before either commits, exercising the durable reservation.
        using (var firstScope = host.CreateScope())
        using (var secondScope = host.CreateScope())
        {
            var first = firstScope.ServiceProvider.GetRequiredService<IContractReviewRepository>();
            var second = secondScope.ServiceProvider.GetRequiredService<IContractReviewRepository>();
            var source = (await first.GetSource(ContractArtifactType.Event, raceId))!;
            var copy = (await second.GetSource(ContractArtifactType.Event, raceId))!;
            var firstReview = await Request(host, raceId);
            var competitor = new ContractReview { VersionId = raceId, Kind = source.Kind, DefinitionId = source.DefinitionId,
                Name = source.Name, ContractKey = source.ContractKey, VersionNumber = source.VersionNumber, RequestedBy = run,
                PayloadSchemaJson = source.PayloadSchemaJson, ContentHash = "reservation-check", Fingerprint = "reservation-check" };
            await ExpectFailure(() => second.Commit(copy, competitor, null, ContractVersionStatus.InReview));
            await Act(host, firstReview, "abort");
        }

        var editId = await Seed(host, run + "-draft-race");
        using (var staleScope = host.CreateScope())
        {
            var db = staleScope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var draft = await db.EventVersions.FirstAsync(x => x.Id == editId);
            await Request(host, editId);
            draft.PayloadSchemaJson = "{\"type\":\"string\"}";
            await ExpectFailure(async () => await db.SaveChangesAsync());
        }

        var rollbackId = await Seed(host, run + "-rollback");
        // A deliberately stale concurrency token must roll back a staged new review as well.
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            var version = await db.EventVersions.FirstAsync(x => x.Id == rollbackId);
            var phantom = new ContractReview { Kind = ContractArtifactType.Event, VersionId = rollbackId,
                DefinitionId = version.EventDefinitionId, ContractKey = run, Name = run, VersionNumber = "1.0.0", RequestedBy = run,
                ContentHash = "rollback-check", Fingerprint = "rollback-check" };
            db.ContractReviews.Add(phantom);
            db.ContractArtifacts.Add(new ContractArtifact { ArtifactType = ContractArtifactType.Event,
                DefinitionId = version.EventDefinitionId, VersionId = rollbackId, Name = run, ContractKey = run + "-rollback",
                VersionNumber = "1.0.0", PayloadSchemaJson = "{}", ContentHash = "rollback-check", SourceStatus = "Deployed" });
            version.Status = ContractVersionStatus.InReview;
            db.Entry(version).Property(x => x.Revision).OriginalValue = -1;
            await ExpectFailure(async () => await db.SaveChangesAsync());
        }
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            Require(!await db.ContractReviews.AnyAsync(x => x.VersionId == rollbackId), "Failed transaction leaked review history.");
            Require(!await db.ContractArtifacts.AnyAsync(x => x.VersionId == rollbackId), "Failed transaction leaked an artifact.");
            Require((await db.EventVersions.FirstAsync(x => x.Id == rollbackId)).Status == ContractVersionStatus.Draft,
                "Failed transaction leaked a lifecycle change.");
        }
        using (var scope = host.CreateScope())
        {
            var catalog = await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
                .Query(new(Search: run.ToUpperInvariant(), Kind: ContractArtifactType.Event, PageSize: 2));
            Require(catalog.Total >= 3 && catalog.Items.Count == 2, "Storage-filtered catalog projection or paging failed.");
        }
        using (var scope = host.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IContractReviewService>();
            foreach (var sort in Enum.GetValues<ContractReviewSort>())
            {
                var all = await service.Query(new(Search: run, PageSize: 100) { Sort = sort, Descending = false });
                var first = await service.Query(new(Search: run, PageSize: 1) { Sort = sort, Descending = false });
                var last = await service.Query(new(Search: run, PageSize: 1) { Sort = sort, Descending = true });
                Require(first.Total == all.Total && first.Items[0].Id == all.Items[0].Id, "Global sort must precede paging.");
                Require(last.Items.Count == 1, "Descending provider ordering failed.");
            }
        }
        await QualifyUnnumberedDrafts(host, run);
        Console.WriteLine($"PASS {provider}: approval isolation, immutable Apply, decision/apply-abort/reservation/draft races, review+artifact rollback, unified Command/reply, approved abort/resubmit, lifecycle preservation, catalog projection/paging, multiple unnumbered drafts and atomic deployment numbering. Fixture prefix: {run}");
    }

    private static async Task QualifyUnnumberedDrafts(ServiceProvider host, string run)
    {
        foreach (var kind in new[] { ContractArtifactType.Event, ContractArtifactType.Command })
        {
            Guid first; Guid second;
            using (var scope = host.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
                if (kind == ContractArtifactType.Event)
                {
                    var parent = new EventDefinition { Key = run + "-draft-event", Name = "Unnumbered event drafts" };
                    var one = new EventVersion { EventDefinitionId = parent.Id, PayloadSchemaJson = "{}" };
                    var two = new EventVersion { EventDefinitionId = parent.Id, PayloadSchemaJson = "{}" };
                    first = one.Id; second = two.Id; db.Events.Add(parent); db.EventVersions.AddRange(one, two);
                }
                else
                {
                    var parent = new CommandDefinition { Key = run + "-draft-command", Name = "Unnumbered command drafts" };
                    var one = new CommandVersion { CommandDefinitionId = parent.Id, PayloadSchemaJson = "{}" };
                    var two = new CommandVersion { CommandDefinitionId = parent.Id, PayloadSchemaJson = "{}" };
                    first = one.Id; second = two.Id; db.Commands.Add(parent); db.CommandVersions.AddRange(one, two);
                }
                await db.SaveChangesAsync();
            }
            var approved = await Act(host, await Request(host, first, kind), "approve");
            Require(approved.VersionNumber == string.Empty, "Approval assigned a semantic version prematurely.");
            await ExpectFailure(() => Act(host, approved, "apply"));
            using (var scope = host.CreateScope()) await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
                .Act(approved.Id, approved.Revision, "apply", "Provider qualification", deploymentVersion: "1.0.0");
            var competing = await Act(host, await Request(host, second, kind), "approve");
            using (var scope = host.CreateScope()) await ExpectFailure(() => scope.ServiceProvider.GetRequiredService<IContractReviewService>()
                .Act(competing.Id, competing.Revision, "apply", "Provider qualification", deploymentVersion: "1.0.0"));
            using (var scope = host.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
                var failed = await db.ContractReviews.AsNoTracking().FirstAsync(x => x.Id == competing.Id);
                Require(failed.Application == ContractReviewApplication.Pending && failed.Revision == competing.Revision,
                    "Duplicate deployment leaked review state.");
                var number = kind == ContractArtifactType.Event ? (await db.EventVersions.AsNoTracking().FirstAsync(x => x.Id == second)).VersionNumber :
                    (await db.CommandVersions.AsNoTracking().FirstAsync(x => x.Id == second)).VersionNumber;
                Require(number == string.Empty, "Duplicate deployment assigned a source number.");
                Require(!await db.ContractArtifacts.AnyAsync(x => x.VersionId == second), "Duplicate deployment leaked an artifact.");
            }
            using (var scope = host.CreateScope()) await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
                .Act(competing.Id, competing.Revision, "apply", "Provider qualification", deploymentVersion: "1.0.1");
            Require((await Artifacts(host, first)).Single().VersionNumber == "1.0.0" &&
                (await Artifacts(host, second)).Single().VersionNumber == "1.0.1", "Deployment did not assign distinct semantic versions.");
        }
    }

    private static async Task<Guid> Seed(ServiceProvider host, string key, ContractVersionStatus status = ContractVersionStatus.Draft)
    {
        using var scope = host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var definition = new EventDefinition { Name = key, Key = key };
        var version = new EventVersion { EventDefinitionId = definition.Id, VersionNumber = "1.0.0", PayloadSchemaJson = "{}", Status = status };
        db.Events.Add(definition); db.EventVersions.Add(version); await db.SaveChangesAsync(); return version.Id;
    }
    private static async Task<ContractReview> Request(ServiceProvider host, Guid id, ContractArtifactType kind = ContractArtifactType.Event,
        ContractReviewOperation operation = ContractReviewOperation.Publish)
    {
        using var scope = host.CreateScope(); return await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
            .Request(kind, id, operation, "Provider qualification");
    }
    private static async Task<ContractReview> Act(ServiceProvider host, ContractReview review, string action)
    {
        using var scope = host.CreateScope(); return await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
            .Act(review.Id, review.Revision, action, "Provider qualification");
    }
    private static async Task<List<ContractArtifact>> Artifacts(ServiceProvider host, Guid id)
    {
        using var scope = host.CreateScope(); return await scope.ServiceProvider.GetRequiredService<KnOwlDbContext>()
            .ContractArtifacts.AsNoTracking().Where(x => x.VersionId == id).ToListAsync();
    }
    private static async Task ExpectFailure(Func<Task> operation)
    {
        try { await operation(); }
        catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException) { return; }
        throw new InvalidOperationException("Expected a guarded or concurrency failure.");
    }
    private static async Task<bool> TryAct(ServiceProvider host, ContractReview review, string action)
    {
        try { await Act(host, review, action); return true; }
        catch (InvalidOperationException) { return false; }
    }
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
