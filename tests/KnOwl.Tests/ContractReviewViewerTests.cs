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
    [Theory]
    [InlineData("type")]
    [InlineData("field")]
    public async Task CatalogVersionViewerUsesSelectedDefinitionWithoutChangingIt(string kind)
    {
        var services = new ServiceCollection();
        services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(Guid.NewGuid().ToString()));
        services.AddKnOwlControlPlaneDistributionStorageEntityFramework();
        services.AddKnOwlControlPlaneApplication(); services.AddKnOwlControlPlaneDistributionApplication();
        using var provider = services.BuildServiceProvider(); using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        Guid parentId; Guid versionId;
        const string typeJson = """{"key":"code","name":"Code","version":"1.0.0","baseType":"string","schema":{"type":"string","pattern":"^[A-Z]+$"}}""";
        const string fieldJson = """{"key":"reference","name":"Reference","version":"1.0.0","dataType":"string","isRequired":true,"isActive":true,"appliesTo":["Field"],"validation":{"minLength":3}}""";
        if (kind == "type")
        {
            var parent = new SchemaTypeDefinition { Key = "code", Name = "Code" };
            var version = new SchemaTypeVersion { SchemaTypeDefinitionId = parent.Id, VersionNumber = "1.0.0", DefinitionJson = typeJson };
            parentId = parent.Id; versionId = version.Id; db.SchemaTypes.Add(parent); db.SchemaTypeVersions.Add(version);
        }
        else
        {
            var parent = new ContractFieldMetadataDefinition { Key = "reference", Name = "Reference" };
            var version = new ContractFieldMetadataVersion { ContractFieldMetadataDefinitionId = parent.Id, VersionNumber = "1.0.0", DefinitionJson = fieldJson };
            parentId = parent.Id; versionId = version.Id; db.ContractFieldMetadataDefinitions.Add(parent); db.ContractFieldMetadataVersions.Add(version);
        }
        await db.SaveChangesAsync();
        var viewer = new KnOwlPayloadSchemaViewerHost(scope.ServiceProvider.GetRequiredService<IEventInteractionService>(),
            scope.ServiceProvider.GetRequiredService<ICommandInteractionService>(), scope.ServiceProvider.GetRequiredService<IContractArtifactRepository>(),
            schemaTypes: scope.ServiceProvider.GetRequiredService<ISchemaTypeInteractionService>(),
            metadataFields: scope.ServiceProvider.GetRequiredService<IContractFieldMetadataInteractionService>(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));
        var result = await viewer.Load(new ButterMorphPayloadSchemaViewerLoadRequest { ContextKey = $"{kind}-version:view:{parentId}:{versionId}" });
        using var json = System.Text.Json.JsonDocument.Parse(result.JsonSchema);
        Assert.Equal("1.0.0", result.Definition.Version);
        if (kind == "type")
        {
            Assert.Equal("^[A-Z]+$", json.RootElement.GetProperty("properties").GetProperty("value").GetProperty("pattern").GetString());
            Assert.Equal("^[A-Z]+$", json.RootElement.GetProperty("x-data-type-schema").GetProperty("pattern").GetString());
            Assert.Equal(typeJson, (await db.SchemaTypeVersions.FindAsync(versionId))!.DefinitionJson);
        }
        else
        {
            Assert.Equal(3, json.RootElement.GetProperty("properties").GetProperty("reference").GetProperty("minLength").GetInt32());
            Assert.Equal("reference", json.RootElement.GetProperty("required")[0].GetString());
            Assert.Equal("reference", json.RootElement.GetProperty("x-custom-field-definition").GetProperty("key").GetString());
            Assert.Equal(fieldJson, (await db.ContractFieldMetadataVersions.FindAsync(versionId))!.DefinitionJson);
        }
    }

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
            scope.ServiceProvider.GetRequiredService<IContractReviewService>(), scope.ServiceProvider.GetRequiredService<IContractReviewRepository>(),
            authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));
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
        var review = new ContractReview { Kind = kind, DefinitionId = Guid.NewGuid(), PayloadSchemaJson = kind == ContractArtifactType.Event ? request : CommandArtifactPayloadDocument.Compose(request, reply) };
        db.ContractReviews.Add(review); await db.SaveChangesAsync();
        var viewer = new KnOwlPayloadSchemaViewerHost(scope.ServiceProvider.GetRequiredService<IEventInteractionService>(),
            scope.ServiceProvider.GetRequiredService<ICommandInteractionService>(), scope.ServiceProvider.GetRequiredService<IContractArtifactRepository>(),
            scope.ServiceProvider.GetRequiredService<IContractReviewService>(), authorizer: new KnOwl.Contracts.Authorization.KnOwlDevelopmentAuthorizer("Testing"));
        var result = await viewer.Load(new ButterMorphPayloadSchemaViewerLoadRequest { ContextKey = $"review:view:{part}:{review.Id}" });
        Assert.Equal(expected, result.JsonSchema); Assert.Equal(string.Empty, result.Message);
    }
}
