using ButterMorph.Web.Razor;
using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Application.Distribution;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Design.Storage;
using KnOwl.ControlPlane.Distribution.Storage;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Distribution;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using KnOwl.ControlPlane.WebUI.ButterMorph;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

/// <summary>Verifies that the read-only viewer resolves historical review documents independently of source metadata.</summary>
public sealed class ContractReviewViewerTests
{
    [Fact]
    public async Task DetailPageRetainsSnapshotWhenSourceMetadataIsMissing()
    {
        var services = new ServiceCollection(); var database = Guid.NewGuid().ToString();
        services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(database));
        services.AddKnOwlControlPlaneApplication();
        using var provider = services.BuildServiceProvider(); using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var review = new ContractReview { Kind = ContractArtifactType.Event, Name = "Retained contract", VersionId = Guid.NewGuid(), PayloadSchemaJson = "{\"type\":\"object\"}" };
        db.ContractReviews.Add(review); await db.SaveChangesAsync();
        var model = new KnOwl.ControlPlane.WebUI.Pages.Contracts.Reviews.DetailsModel(
            scope.ServiceProvider.GetRequiredService<IContractReviewService>(), scope.ServiceProvider.GetRequiredService<IContractReviewRepository>());
        Assert.IsType<Microsoft.AspNetCore.Mvc.RazorPages.PageResult>(await model.OnGetAsync(review.Id, CancellationToken.None));
        Assert.False(model.SourceAvailable); Assert.Equal(review.PayloadSchemaJson, model.Review.PayloadSchemaJson);
    }

    [Theory]
    [InlineData(ContractArtifactType.Event, "request", "{\"type\":\"object\"}", null, "{\"type\":\"object\"}")]
    [InlineData(ContractArtifactType.Command, "request", "{\"type\":\"object\"}", "{\"type\":\"string\"}", "{\"type\":\"object\"}")]
    [InlineData(ContractArtifactType.Command, "reply", "{\"type\":\"object\"}", "{\"type\":\"string\"}", "{\"type\":\"string\"}")]
    public async Task ViewerUsesSubmittedSnapshotWithoutRequiringSource(ContractArtifactType kind, string part, string request, string? reply, string expected)
    {
        var services = new ServiceCollection();
        services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddKnOwlControlPlaneDistributionStorageEntityFramework();
        services.AddKnOwlControlPlaneApplication(); services.AddKnOwlControlPlaneDistributionApplication();
        using var provider = services.BuildServiceProvider(); using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var review = new ContractReview { Kind = kind, PayloadSchemaJson = kind == ContractArtifactType.Event ? request : CommandArtifactPayloadDocument.Compose(request, reply) };
        db.ContractReviews.Add(review); await db.SaveChangesAsync();
        var viewer = new KnOwlPayloadSchemaViewerHost(scope.ServiceProvider.GetRequiredService<IEventInteractionService>(),
            scope.ServiceProvider.GetRequiredService<ICommandInteractionService>(), scope.ServiceProvider.GetRequiredService<IContractArtifactRepository>(),
            scope.ServiceProvider.GetRequiredService<IContractReviewService>());
        var result = await viewer.Load(new ButterMorphPayloadSchemaViewerLoadRequest { ContextKey = $"review:view:{part}:{review.Id}" });
        Assert.Equal(expected, result.JsonSchema); Assert.Equal(string.Empty, result.Message);
    }
}
