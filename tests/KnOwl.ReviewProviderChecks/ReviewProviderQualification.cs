using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Design.Storage;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.ReviewProviderChecks;

/// <summary>Exercises real shared Athena storage without deleting databases or unrelated records.</summary>
public sealed class ReviewProviderQualification
{
    public async Task Run(string[] args)
    {
        var provider = args.Single();
        var connection = Environment.GetEnvironmentVariable("KNOWL_REVIEW_CHECK_CONNECTION")
            ?? throw new InvalidOperationException("A protected provider-check connection is required.");
        var services = new ServiceCollection();
        services.AddKnOwlControlPlaneStorageEntityFramework(options =>
        {
            if (provider == "sql") options.UseSqlServer(connection);
            else if (provider == "mongo") options.UseMongoDB(connection, "Athena");
            else throw new InvalidOperationException("Expected sql or mongo.");
        });
        services.AddKnOwlControlPlaneApplication();
        await using var host = services.BuildServiceProvider();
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
            version.Status = ContractVersionStatus.InReview;
            db.Entry(version).Property(x => x.Revision).OriginalValue = -1;
            await ExpectFailure(async () => await db.SaveChangesAsync());
        }
        using (var scope = host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            Require(!await db.ContractReviews.AnyAsync(x => x.VersionId == rollbackId), "Failed transaction leaked review history.");
            Require((await db.EventVersions.FirstAsync(x => x.Id == rollbackId)).Status == ContractVersionStatus.Draft,
                "Failed transaction leaked a lifecycle change.");
        }
        Console.WriteLine($"PASS {provider}: request, approval isolation, explicit immutable Apply, stale decisions, duplicate application, reservation and draft races, transactional rollback. Fixture prefix: {run}");
    }

    private static async Task<Guid> Seed(ServiceProvider host, string key)
    {
        using var scope = host.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var definition = new EventDefinition { Name = key, Key = key };
        var version = new EventVersion { EventDefinitionId = definition.Id, VersionNumber = "1.0.0", PayloadSchemaJson = "{}" };
        db.Events.Add(definition); db.EventVersions.Add(version); await db.SaveChangesAsync(); return version.Id;
    }
    private static async Task<ContractReview> Request(ServiceProvider host, Guid id)
    {
        using var scope = host.CreateScope(); return await scope.ServiceProvider.GetRequiredService<IContractReviewService>()
            .Request(ContractArtifactType.Event, id, ContractReviewOperation.Publish, "Provider qualification");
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
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
