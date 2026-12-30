using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Authorization;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Distribution.Storage;
using KnOwl.ControlPlane.Application.Distribution.Artifacts;
using KnOwl.ControlPlane.Application.Distribution.ReleaseBundles;
using KnOwl.ControlPlane.Application.Distribution.ArtifactDelivery;
using KnOwl.WolfAuth;
using KnOwl.Documentation.Api;
using KnOwl.Documentation.Application;
using KnOwl.Runtime.Api;
using KnOwl.Runtime.Application.Catalog;
using KnOwl.Runtime.Core;
using KnOwl.Runtime.Storage;
using KnOwl.Runtime.Application.Security;
using KnOwl.Runtime.Distribution;
using System.Reflection;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using WolfAuth;
using WolfAuth.AspNetCore;
using Xunit;

namespace KnOwl.Tests;

/// <summary>Proves API requests cannot bypass role checks or mutate state on denial.</summary>
public sealed class KnOwlReviewAuthorizationApiTests
{
    /// <summary>Authoritative HTTP role checks reject non-reviewers before the application service runs.</summary>
    [Theory]
    [InlineData("contributor", "approve", false)]
    [InlineData("contributor", "apply", false)]
    [InlineData("contributor", " APPROVE ", false)]
    [InlineData("operator", "approve", false)]
    [InlineData("viewer", "reject", false)]
    [InlineData("reviewer", "approve", true)]
    [InlineData("reviewer", "apply", true)]
    public async Task ReviewActionsAreCheckedBeforeMutation(string role, string action, bool allowed)
    {
        var reviews = new Reviews();
        var key = new KnOwlResourceKeyFactory().Create(reviews.Item.Kind, reviews.Item.DefinitionId);
        var (authorizer, audit) = Authorizer(role, ownsResource: true, resourceKey: key);
        using var server = Server(reviews, authorizer);
        using var client = server.GetTestClient();
        var response = await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/{reviews.Item.Id}/actions",
            new ActOnContractReview(1, action));
        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(allowed ? 1 : 0, reviews.Mutations);
        if (!allowed)
        {
            Assert.Equal(ContractReviewDecision.Pending, reviews.Item.Decision);
            Assert.False(Assert.Single(await audit.GetRecentAsync()).Succeeded);
        }
    }

    /// <summary>A contributor can submit a review without inheriting approval rights from the old coarse write policy.</summary>
    [Fact]
    public async Task ContributorCanSubmitButCannotApprove()
    {
        var reviews = new Reviews();
        var key = new KnOwlResourceKeyFactory().Create(reviews.Item.Kind, reviews.Item.DefinitionId);
        using var server = Server(reviews, Authorizer("contributor", ownsResource: true, resourceKey: key).Authorizer);
        using var client = server.GetTestClient();
        using var response = await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/events/{reviews.Item.VersionId}",
            new RequestContractReview(ContractReviewOperation.Publish));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, reviews.Submissions);
        Assert.Equal(0, reviews.Mutations);
    }

    /// <summary>A review snapshot does not grant its non-owning Reviewer permission to view or decide the source contract.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReviewReferenceCannotBypassDefinitionOwnership(bool act)
    {
        var reviews = new Reviews();
        var key = new KnOwlResourceKeyFactory().Create(reviews.Item.Kind, reviews.Item.DefinitionId);
        var (authorizer, audit) = Authorizer("reviewer", ownsResource: false, resourceKey: key);
        using var server = Server(reviews, authorizer);
        using var client = server.GetTestClient();
        using var response = act
            ? await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/{reviews.Item.Id}/actions", new ActOnContractReview(1, "approve"))
            : await client.GetAsync($"/api/v1/control-plane/reviews/{reviews.Item.Id}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, reviews.Mutations);
        Assert.Equal(ContractReviewDecision.Pending, reviews.Item.Decision);
        Assert.Equal(key, Assert.Single(await audit.GetRecentAsync()).Metadata["resourceKey"]);
    }

    /// <summary>Review paging totals and rows describe only owned definitions rather than leaking the complete catalog count.</summary>
    [Fact]
    public async Task ReviewCatalogFiltersBeforePagingAndCount()
    {
        var reviews = new Reviews();
        var ownRoot = reviews.Item.DefinitionId;
        var key = new KnOwlResourceKeyFactory().Create(ContractArtifactType.Event, ownRoot);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: true, resourceKey: key);
        foreach (var root in new[] { Guid.NewGuid(), ownRoot })
            reviews.Summaries.Add(new(Guid.NewGuid(), ContractArtifactType.Event, root, Guid.NewGuid(), "key", "Name", "1.0.0",
                ContractReviewOperation.Publish, ContractReviewDecision.Pending, default, "author", DateTime.UtcNow, null));
        using var server = Server(reviews, authorizer);
        using var response = await server.GetTestClient().GetAsync("/api/v1/control-plane/reviews?PageSize=1");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(1, payload.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(ownRoot, Assert.Single(payload.RootElement.GetProperty("items").EnumerateArray()).GetProperty("definitionId").GetGuid());
        Assert.Empty(await audit.GetRecentAsync());
    }

    /// <summary>Missing authorizers do not silently allow a bare host to approve a contract.</summary>
    [Fact]
    public async Task UnconfiguredHostIsDenied()
    {
        var reviews = new Reviews();
        using var server = Server(reviews, null);
        using var response = await server.GetTestClient().PostAsJsonAsync($"/api/v1/control-plane/reviews/{reviews.Item.Id}/actions",
            new ActOnContractReview(1, "approve"));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, reviews.Mutations);
    }

    /// <summary>Existing explicit host policies remain authoritative in a host without WolfAuth.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExplicitHostPolicyIsPreserved(bool allowed)
    {
        var reviews = new Reviews();
        using var server = Server(reviews, new KnOwlDevelopmentAuthorizer("Testing"), allowed);
        using var response = await server.GetTestClient().PostAsJsonAsync($"/api/v1/control-plane/reviews/{reviews.Item.Id}/actions",
            new ActOnContractReview(1, "approve"));
        Assert.Equal(allowed ? HttpStatusCode.OK : HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(allowed ? 1 : 0, reviews.Mutations);
    }

    /// <summary>A passing custom host policy cannot override an explicit authorizer denial.</summary>
    [Fact]
    public async Task HostPolicyCannotBypassConfiguredAuthorizer()
    {
        var reviews = new Reviews();
        using var server = Server(reviews, Authorizer("contributor").Authorizer, true);
        using var response = await server.GetTestClient().PostAsJsonAsync($"/api/v1/control-plane/reviews/{reviews.Item.Id}/actions",
            new ActOnContractReview(1, "approve"));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, reviews.Mutations);
    }

    /// <summary>A generic event or command edit permission cannot authorize approval or deployment through the transition route.</summary>
    [Theory]
    [InlineData("events", "contributor", ContractVersionStatus.Approved)]
    [InlineData("commands", "contributor", ContractVersionStatus.Approved)]
    [InlineData("events", "contributor", ContractVersionStatus.Deployed)]
    [InlineData("commands", "contributor", ContractVersionStatus.Deployed)]
    [InlineData("events", "operator", ContractVersionStatus.Approved)]
    [InlineData("commands", "reviewer", ContractVersionStatus.Deployed)]
    public async Task TransitionCannotBypassRoleBoundary(string kind, string role, ContractVersionStatus target)
    {
        var (authorizer, audit) = Authorizer(role);
        var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
        var commands = DispatchProxy.Create<ICommandInteractionService, ApplicationProbe>();
        var promotion = DispatchProxy.Create<IContractVersionPromotionService, ApplicationProbe>();
        using var server = new HostBuilder().ConfigureWebHost(builder => builder.UseTestServer()
            .ConfigureServices(services =>
            {
                services.AddRouting(); services.AddLogging(); services.AddSingleton(authorizer);
                services.AddSingleton(events); services.AddSingleton(commands); services.AddSingleton(promotion);
            }).Configure(app =>
            {
                app.UseRouting();
                app.UseEndpoints(endpoints => endpoints.MapKnOwlControlPlaneApi(new KnOwlApiAuthorizationOptions()));
            })).Start();
        using var response = await server.GetTestClient().PostAsJsonAsync(
            $"/api/v1/control-plane/{kind}/{Guid.NewGuid()}/versions/{Guid.NewGuid()}/transition", new TransitionVersionRequest(target));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, ((ApplicationProbe)(object)events).Calls + ((ApplicationProbe)(object)commands).Calls +
            ((ApplicationProbe)(object)promotion).Calls);
        Assert.False(Assert.Single(await audit.GetRecentAsync()).Succeeded);
    }

    /// <summary>Editing event or command metadata does not grant the separate contract-version creation action.</summary>
    [Theory]
    [InlineData("events", "knowl.events.write")]
    [InlineData("commands", "knowl.commands.write")]
    public async Task DomainWriteDoesNotCreateContractVersions(string kind, string domainPermission)
    {
        var (authorizer, audit) = Authorizer("unused", domainPermission);
        Assert.True((await authorizer.AuthorizeAsync(new() { PermissionKey = domainPermission, RecordAttempt = false })).IsAllowed);
        var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
        var commands = DispatchProxy.Create<ICommandInteractionService, ApplicationProbe>();
        using var server = new HostBuilder().ConfigureWebHost(builder => builder.UseTestServer()
            .ConfigureServices(services =>
            {
                services.AddRouting(); services.AddLogging(); services.AddSingleton(authorizer);
                services.AddSingleton(events); services.AddSingleton(commands);
            }).Configure(app =>
            {
                app.UseRouting();
                app.UseEndpoints(endpoints => endpoints.MapKnOwlControlPlaneApi(new KnOwlApiAuthorizationOptions()));
            })).Start();
        using var response = await server.GetTestClient().PostAsJsonAsync($"/api/v1/control-plane/{kind}/{Guid.NewGuid()}/versions",
            new { payloadSchemaJson = "{}", requestDefinitionJson = "{}", comment = "draft" });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, ((ApplicationProbe)(object)events).Calls + ((ApplicationProbe)(object)commands).Calls);
        Assert.False(Assert.Single(await audit.GetRecentAsync()).Succeeded);
    }

    /// <summary>Contributor permissions do not bypass the owning team's membership on a direct definition URL.</summary>
    [Theory]
    [InlineData("events", true)]
    [InlineData("events", false)]
    [InlineData("commands", true)]
    [InlineData("commands", false)]
    public async Task DirectDefinitionReadRequiresOwnerMembership(string kind, bool isOwner)
    {
        var id = Guid.NewGuid();
        var key = new KnOwlResourceKeyFactory().Create(kind == "events" ? KnOwlResourceKind.EventDefinition : KnOwlResourceKind.CommandDefinition, id);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: isOwner, resourceKey: key);
        var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
        var commands = DispatchProxy.Create<ICommandInteractionService, ApplicationProbe>();
        using var server = new HostBuilder().ConfigureWebHost(builder => builder.UseTestServer()
            .ConfigureServices(services =>
            {
                services.AddRouting(); services.AddLogging(); services.AddSingleton(authorizer);
                services.AddSingleton(events); services.AddSingleton(commands);
            }).Configure(app =>
            {
                app.UseRouting();
                app.UseEndpoints(endpoints => endpoints.MapKnOwlControlPlaneApi(new KnOwlApiAuthorizationOptions()));
            })).Start();
        using var response = await server.GetTestClient().GetAsync($"/api/v1/control-plane/{kind}/{id}");
        Assert.Equal(isOwner ? HttpStatusCode.OK : HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(isOwner ? 1 : 0, ((ApplicationProbe)(object)events).Calls + ((ApplicationProbe)(object)commands).Calls);
        if (!isOwner)
        {
            var denied = Assert.Single(await audit.GetRecentAsync());
            Assert.False(denied.Succeeded);
            Assert.Equal(key, denied.Metadata["resourceKey"]);
        }
    }

    /// <summary>Collection responses contain only owned roots even when the actor has the contributor role.</summary>
    [Theory]
    [InlineData("events")]
    [InlineData("commands")]
    public async Task DefinitionListsExcludeNonOwnedResources(string kind)
    {
        var id = Guid.NewGuid();
        var key = new KnOwlResourceKeyFactory().Create(kind == "events" ? KnOwlResourceKind.EventDefinition : KnOwlResourceKind.CommandDefinition, id);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: true, resourceKey: key);
        var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
        var commands = DispatchProxy.Create<ICommandInteractionService, ApplicationProbe>();
        ((ApplicationProbe)(object)events).EventRows = [new() { Id = id, Key = "owned", Name = "Owned" },
            new() { Id = Guid.NewGuid(), Key = "secret", Name = "Unrelated team" }];
        ((ApplicationProbe)(object)commands).CommandRows = [new() { Id = id, Key = "owned", Name = "Owned" },
            new() { Id = Guid.NewGuid(), Key = "secret", Name = "Unrelated team" }];
        using var server = new HostBuilder().ConfigureWebHost(builder => builder.UseTestServer()
            .ConfigureServices(services =>
            {
                services.AddRouting(); services.AddLogging(); services.AddSingleton(authorizer);
                services.AddSingleton(events); services.AddSingleton(commands);
            }).Configure(app =>
            {
                app.UseRouting();
                app.UseEndpoints(endpoints => endpoints.MapKnOwlControlPlaneApi(new KnOwlApiAuthorizationOptions()));
            })).Start();
        using var response = await server.GetTestClient().GetAsync($"/api/v1/control-plane/{kind}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var payload = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(id, Assert.Single(payload.RootElement.EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Empty(await audit.GetRecentAsync());
    }

    /// <summary>Search and total counts are computed after ownership filtering rather than exposing hidden definitions.</summary>
    [Fact]
    public async Task EventPageSearchAndCountDoNotLeakNonOwnedResources()
    {
        var id = Guid.NewGuid();
        var key = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.EventDefinition, id);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: true, resourceKey: key);
        var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
        ((ApplicationProbe)(object)events).EventRows = [new() { Id = id, Key = "owned", Name = "Owned" },
            new() { Id = Guid.NewGuid(), Key = "secret", Name = "Secret" }];
        var page = new KnOwl.ControlPlane.WebUI.Pages.Contracts.Events.IndexModel(events, new(authorizer)) { Search = "secret" };
        await page.OnGetAsync(CancellationToken.None);
        Assert.Equal(1, page.TotalEvents);
        Assert.Empty(page.Events);
        Assert.Empty(await audit.GetRecentAsync());
    }

    /// <summary>Razor ownership uses the authoritative bound handler or form identifier before reading or writing.</summary>
    [Theory]
    [InlineData("GET", true)]
    [InlineData("GET", false)]
    [InlineData("POST", true)]
    [InlineData("POST", false)]
    public async Task EventPageEnforcesOwnershipForRouteAndForm(string method, bool isOwner)
    {
        var id = Guid.NewGuid();
        var key = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.EventDefinition, id);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: isOwner, resourceKey: key);
        var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
        var model = new KnOwl.ControlPlane.WebUI.Pages.Contracts.Events.EditModel(events) { Id = id };
        var page = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext
        {
            HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext(),
            RouteData = new Microsoft.AspNetCore.Routing.RouteData(),
            ActionDescriptor = new Microsoft.AspNetCore.Mvc.RazorPages.CompiledPageActionDescriptor { EndpointMetadata = [] }
        };
        page.HttpContext.Request.Method = method;
        var descriptor = new Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure.HandlerMethodDescriptor
        { MethodInfo = model.GetType().GetMethod(method == "GET" ? "OnGetAsync" : "OnPostAsync")!, HttpMethod = method };
        var context = new Microsoft.AspNetCore.Mvc.Filters.PageHandlerExecutingContext(page, [], descriptor,
            method == "GET" ? new Dictionary<string, object?> { ["id"] = id } : new Dictionary<string, object?>(), model);
        var called = false;
        await new KnOwl.WebUI.Shell.KnOwlPageAuthorizationFilter(authorizer).OnPageHandlerExecutionAsync(context, () =>
        {
            called = true;
            return Task.FromResult(new Microsoft.AspNetCore.Mvc.Filters.PageHandlerExecutedContext(page, [], descriptor, model));
        });
        Assert.Equal(isOwner, called);
        Assert.Equal(0, ((ApplicationProbe)(object)events).Calls);
        if (!isOwner)
        {
            Assert.Equal(403, Assert.IsType<Microsoft.AspNetCore.Mvc.ObjectResult>(context.Result).StatusCode);
            Assert.Equal(key, Assert.Single(await audit.GetRecentAsync()).Metadata["resourceKey"]);
        }
    }

    /// <summary>Direct designer saves cannot bypass ownership through the adapter rather than an HTTP route.</summary>
    [Fact]
    public async Task DirectDesignerSaveDeniesNonOwnerBeforeDataAccess()
    {
        var id = Guid.NewGuid();
        var key = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.SchemaType, id);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: false, resourceKey: key);
        var types = DispatchProxy.Create<ISchemaTypeInteractionService, ApplicationProbe>();
        var designer = new KnOwl.ControlPlane.WebUI.ButterMorph.KnOwlSchemaTypeDesignerHost(types, authorizer);
        await Assert.ThrowsAsync<KnOwlAuthorizationException>(() => designer.Save(new()
        {
            ContextKey = $"type-version:new:{id}", Definition = new() { Key = "owned", Name = "Owned" }
        }));
        Assert.Equal(0, ((ApplicationProbe)(object)types).Calls);
        Assert.Equal(key, Assert.Single(await audit.GetRecentAsync()).Metadata["resourceKey"]);
    }

    /// <summary>A direct version viewer resolves the stored parent rather than trusting a caller-supplied owner.</summary>
    [Fact]
    public async Task VersionViewerDeniesNonOwnerOfActualParent()
    {
        var parent = Guid.NewGuid();
        var version = new EventVersion { EventDefinitionId = parent, PayloadSchemaJson = "{\"secret\":true}" };
        var key = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.EventDefinition, parent);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: false, resourceKey: key);
        var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
        ((ApplicationProbe)(object)events).EventVersion = version;
        var viewer = new KnOwl.ControlPlane.WebUI.ButterMorph.KnOwlPayloadSchemaViewerHost(events, null!, null!, authorizer: authorizer);
        await Assert.ThrowsAsync<KnOwlAuthorizationException>(() => viewer.Load(new() { ContextKey = $"event-version:view:{version.Id}" }));
        Assert.Equal(1, ((ApplicationProbe)(object)events).Calls);
        Assert.Equal(key, Assert.Single(await audit.GetRecentAsync()).Metadata["resourceKey"]);
    }

    /// <summary>An owned parent ID cannot authorize transitioning another definition's version.</summary>
    [Theory]
    [InlineData("events")]
    [InlineData("commands")]
    public async Task TransitionRejectsForeignVersionUnderOwnedParent(string kind)
    {
        var parent = Guid.NewGuid();
        var foreignVersion = Guid.NewGuid();
        var key = new KnOwlResourceKeyFactory().Create(kind == "events" ? KnOwlResourceKind.EventDefinition : KnOwlResourceKind.CommandDefinition, parent);
        var (authorizer, _) = Authorizer("operator", ownsResource: true, resourceKey: key);
        var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
        var commands = DispatchProxy.Create<ICommandInteractionService, ApplicationProbe>();
        ((ApplicationProbe)(object)events).EventRows = [new() { Id = parent, Key = "owned", Name = "Owned",
            Versions = [new() { EventDefinitionId = parent }] }];
        ((ApplicationProbe)(object)commands).CommandRows = [new() { Id = parent, Key = "owned", Name = "Owned",
            Versions = [new() { CommandDefinitionId = parent }] }];
        var promotion = DispatchProxy.Create<IContractVersionPromotionService, ApplicationProbe>();
        using var server = new HostBuilder().ConfigureWebHost(builder => builder.UseTestServer()
            .ConfigureServices(services =>
            {
                services.AddRouting(); services.AddLogging(); services.AddSingleton(authorizer);
                services.AddSingleton(events); services.AddSingleton(commands); services.AddSingleton(promotion);
            }).Configure(app =>
            {
                app.UseRouting();
                app.UseEndpoints(endpoints => endpoints.MapKnOwlControlPlaneApi(new KnOwlApiAuthorizationOptions()));
            })).Start();
        using var response = await server.GetTestClient().PostAsJsonAsync(
            $"/api/v1/control-plane/{kind}/{parent}/versions/{foreignVersion}/transition",
            new TransitionVersionRequest(ContractVersionStatus.Deployed));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, ((ApplicationProbe)(object)promotion).Calls);
    }

    /// <summary>Direct page transitions also validate the version belongs to the parent before invoking promotion.</summary>
    [Fact]
    public async Task EventPageTransitionRejectsForeignVersion()
    {
        var parent = new EventDefinition { Key = "owned", Name = "Owned" };
        parent.Versions.Add(new() { EventDefinitionId = parent.Id });
        var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
        ((ApplicationProbe)(object)events).EventRows = [parent];
        var promotion = DispatchProxy.Create<IContractVersionPromotionService, ApplicationProbe>();
        var page = new KnOwl.ControlPlane.WebUI.Pages.Contracts.Events.ViewModel(events, promotion, null!);
        var result = await page.OnPostTransitionAsync(parent.Id, Guid.NewGuid(), ContractVersionStatus.Deployed, CancellationToken.None);
        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(result);
        Assert.Equal(0, ((ApplicationProbe)(object)promotion).Calls);
    }

    /// <summary>Form catalogs do not serialize another team's stored schema while retaining visible owned types.</summary>
    [Fact]
    public async Task SchemaSelectionCatalogExcludesForeignRoots()
    {
        var owned = new SchemaTypeDefinition { Key = "owned", Name = "Owned schema", IsSystem = false };
        var foreign = new SchemaTypeDefinition { Key = "secret", Name = "Secret schema", IsSystem = false };
        var key = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.SchemaType, owned.Id);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: true, resourceKey: key);
        var types = DispatchProxy.Create<ISchemaTypeInteractionService, ApplicationProbe>();
        ((ApplicationProbe)(object)types).SchemaTypeRows = [
            new() { SchemaTypeDefinitionId = owned.Id, SchemaTypeDefinition = owned, DefinitionJson = "{}" },
            new() { SchemaTypeDefinitionId = foreign.Id, SchemaTypeDefinition = foreign, DefinitionJson = "{}" }];
        var json = await KnOwl.ControlPlane.WebUI.SchemaTypes.SchemaTypeCatalog.GetSelectableTypesJsonAsync(types, authorizer);
        Assert.Contains("Owned schema", json);
        Assert.DoesNotContain("Secret schema", json);
        Assert.Empty(await audit.GetRecentAsync());
    }

    /// <summary>Release creation, planning and distribution cannot authorize a foreign artifact through a bundle reference.</summary>
    [Theory]
    [InlineData("create")]
    [InlineData("plan")]
    [InlineData("execute")]
    [InlineData("combined")]
    public async Task ReleaseMutationsRejectForeignArtifact(string operation)
    {
        var artifact = new ContractArtifact { ArtifactType = ContractArtifactType.Event, DefinitionId = Guid.NewGuid() };
        var release = new ContractRelease { Name = "Bundle", Items = [new() { ArtifactId = artifact.Id, Artifact = artifact }] };
        var key = new KnOwlResourceKeyFactory().Create(artifact.ArtifactType, artifact.DefinitionId);
        var (authorizer, audit) = Authorizer("operator", ownsResource: false, resourceKey: key);
        var artifacts = DispatchProxy.Create<IContractArtifactRepository, ApplicationProbe>();
        ((ApplicationProbe)(object)artifacts).ArtifactRows = [artifact];
        var releases = DispatchProxy.Create<IContractReleaseRepository, ApplicationProbe>();
        ((ApplicationProbe)(object)releases).ReleaseRows = [release];
        var creation = DispatchProxy.Create<IContractReleaseInteractionService, ApplicationProbe>();
        var execution = DispatchProxy.Create<IContractReleaseExecutionService, ApplicationProbe>();
        using var server = new HostBuilder().ConfigureWebHost(builder => builder.UseTestServer()
            .ConfigureServices(services =>
            {
                services.AddRouting(); services.AddLogging(); services.AddSingleton(authorizer);
                services.AddSingleton(artifacts); services.AddSingleton(releases); services.AddSingleton(creation); services.AddSingleton(execution);
            }).Configure(app =>
            {
                app.UseRouting();
                app.UseEndpoints(endpoints => endpoints.MapKnOwlControlPlaneApi(new KnOwlApiAuthorizationOptions()));
            })).Start();
        object body = new { name = "Bundle", description = "", artifactIds = new[] { artifact.Id },
            runtimeNodeIds = new[] { Guid.NewGuid() }, rolloutGroup = "qa", initiatedBy = "caller-value" };
        var path = operation switch
        {
            "create" => "/api/v1/control-plane/releases",
            "plan" => $"/api/v1/control-plane/releases/{release.Id}/plan",
            "execute" => $"/api/v1/control-plane/releases/{release.Id}/execute",
            _ => "/api/v1/control-plane/releases/execute"
        };
        using var response = await server.GetTestClient().PostAsJsonAsync(path, body);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, ((ApplicationProbe)(object)creation).Calls + ((ApplicationProbe)(object)execution).Calls);
        Assert.Equal(ContractReleaseStatus.Draft, release.Status);
        Assert.Equal(key, Assert.Single(await audit.GetRecentAsync()).Metadata["resourceKey"]);
    }

    /// <summary>Artifact summaries stay hidden and build endpoints resolve the actual version owner before entering the builder.</summary>
    [Fact]
    public async Task ArtifactListAndBuildCannotBypassDefinitionOwnership()
    {
        var artifact = new ContractArtifact { ArtifactType = ContractArtifactType.Event, DefinitionId = Guid.NewGuid() };
        var key = new KnOwlResourceKeyFactory().Create(artifact.ArtifactType, artifact.DefinitionId);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: false, resourceKey: key);
        var artifacts = DispatchProxy.Create<IContractArtifactRepository, ApplicationProbe>();
        ((ApplicationProbe)(object)artifacts).ArtifactRows = [artifact];
        var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
        ((ApplicationProbe)(object)events).EventVersion = new() { EventDefinitionId = artifact.DefinitionId };
        var builder = DispatchProxy.Create<IContractArtifactBuilder, ApplicationProbe>();
        using var server = new HostBuilder().ConfigureWebHost(host => host.UseTestServer().ConfigureServices(services =>
        {
            services.AddRouting(); services.AddLogging(); services.AddSingleton(authorizer);
            services.AddSingleton(artifacts); services.AddSingleton(events); services.AddSingleton(builder);
        }).Configure(app =>
        {
            app.UseRouting(); app.UseEndpoints(endpoints => endpoints.MapKnOwlControlPlaneApi(new KnOwlApiAuthorizationOptions()));
        })).Start();
        using var list = await server.GetTestClient().GetAsync("/api/v1/control-plane/artifacts");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var payload = System.Text.Json.JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.Empty(payload.RootElement.EnumerateArray());
        using var build = await server.GetTestClient().PostAsync(
            $"/api/v1/control-plane/artifacts/events/{((ApplicationProbe)(object)events).EventVersion!.Id}/build", null);
        Assert.Equal(HttpStatusCode.Forbidden, build.StatusCode);
        Assert.Equal(0, ((ApplicationProbe)(object)builder).Calls);
        Assert.Equal(key, Assert.Single(await audit.GetRecentAsync()).Metadata["resourceKey"]);
    }

    /// <summary>An owned release route cannot push a target belonging to a different bundle.</summary>
    [Fact]
    public async Task ReleasePageCannotPushUnrelatedTarget()
    {
        var release = new ContractRelease { Name = "Owned bundle" };
        var releases = DispatchProxy.Create<IContractReleaseRepository, ApplicationProbe>();
        ((ApplicationProbe)(object)releases).ReleaseRows = [release];
        var delivery = DispatchProxy.Create<IArtifactDeliveryInteractionService, ApplicationProbe>();
        var execution = DispatchProxy.Create<IContractReleaseExecutionService, ApplicationProbe>();
        var page = new KnOwl.ControlPlane.WebUI.Pages.Contracts.ContractReleases.ViewModel(releases, delivery, execution,
            authorizer: new KnOwlDevelopmentAuthorizer("Testing"));
        var result = await page.OnPostPushTargetAsync(release.Id, Guid.NewGuid(), CancellationToken.None);
        Assert.IsType<Microsoft.AspNetCore.Mvc.NotFoundResult>(result);
        Assert.Equal(0, ((ApplicationProbe)(object)delivery).Calls);
    }

    /// <summary>Runtime administration retains original definition ownership in lists, exact API reads and Razor details.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RuntimeAdministrationRequiresDefinitionOwnership(bool isOwner)
    {
        var artifact = new RuntimeContractArtifact { ArtifactType = ContractArtifactType.Event, DefinitionId = Guid.NewGuid(),
            Name = "Stored", ContractKey = "stored", VersionNumber = "1.0.0", PayloadSchemaJson = "{\"private\":true}" };
        var key = new KnOwlResourceKeyFactory().Create(artifact.ArtifactType, artifact.DefinitionId);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: isOwner, resourceKey: key);
        var catalog = DispatchProxy.Create<IRuntimeContractCatalogService, ApplicationProbe>();
        ((ApplicationProbe)(object)catalog).RuntimeRows = [artifact];
        using var server = new HostBuilder().ConfigureWebHost(host => host.UseTestServer().ConfigureServices(services =>
        {
            services.AddRouting(); services.AddLogging(); services.AddSingleton(authorizer); services.AddSingleton(catalog);
        }).Configure(app =>
        {
            app.UseRouting(); app.UseEndpoints(endpoints => endpoints.MapKnOwlRuntimeApi(new KnOwlApiAuthorizationOptions()));
        })).Start();
        using var client = server.GetTestClient();
        using var list = await client.GetAsync("/api/v1/runtime/artifacts");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var payload = System.Text.Json.JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.Equal(isOwner ? 1 : 0, payload.RootElement.GetArrayLength());
        using var detail = await client.GetAsync("/api/v1/runtime/artifacts/events/stored/versions/1.0.0");
        Assert.Equal(isOwner ? HttpStatusCode.OK : HttpStatusCode.Forbidden, detail.StatusCode);
        var index = new KnOwl.Runtime.WebUI.Pages.Artifacts.IndexModel(catalog, authorizer);
        await index.OnGet(CancellationToken.None);
        Assert.Equal(isOwner ? 1 : 0, index.TotalArtifacts);
        if (!isOwner)
        {
            Assert.Equal(key, Assert.Single(await audit.GetRecentAsync()).Metadata["resourceKey"]);
            var page = new KnOwl.Runtime.WebUI.Pages.Artifacts.ViewModel(catalog, authorizer);
            Assert.Equal(403, Assert.IsType<Microsoft.AspNetCore.Mvc.StatusCodeResult>(await page.OnGet(artifact.Id, CancellationToken.None)).StatusCode);
            Assert.Null(page.Artifact);
            Assert.Equal("{}", page.PrettyPayloadSchemaJson);
        }
    }

    /// <summary>Documentation import publishes immediately and therefore requires publication, rather than edit, permission.</summary>
    [Theory]
    [InlineData("viewer", false)]
    [InlineData("contributor", false)]
    [InlineData("reviewer", false)]
    [InlineData("operator", true)]
    [InlineData("administrator", true)]
    public async Task DocumentationImportRequiresPublication(string role, bool allowed)
    {
        var space = new KnOwl.Documentation.DocumentationSpace { Key = "owned", Name = "Owned" };
        var key = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.DocumentationSpace, space.Id);
        var (authorizer, audit) = Authorizer(role, ownsResource: true, resourceKey: key);
        var docs = DispatchProxy.Create<IDocumentationInteractionService, ApplicationProbe>();
        ((ApplicationProbe)(object)docs).DocumentationSpaces = [space];
        using var server = SurfaceServer(authorizer, docs);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("1.0.0"), "versionNumber");
        using var response = await server.GetTestClient().PostAsync(
            $"/api/v1/documentation/pages/{Guid.NewGuid()}/versions", form);
        // An allowed caller reaches the existing missing-file validation; denied callers never enter the handler.
        Assert.Equal(allowed ? HttpStatusCode.BadRequest : HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(allowed ? 2 : 0, ((ApplicationProbe)(object)docs).Calls);
        if (!allowed) Assert.False(Assert.Single(await audit.GetRecentAsync()).Succeeded);
    }

    /// <summary>Documentation spaces are hidden in collection results and cannot be entered by guessing their key.</summary>
    [Fact]
    public async Task DocumentationListAndTopicRouteExcludeNonOwner()
    {
        var space = new KnOwl.Documentation.DocumentationSpace { Key = "secret", Name = "Secret" };
        var key = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.DocumentationSpace, space.Id);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: false, resourceKey: key);
        var docs = DispatchProxy.Create<IDocumentationInteractionService, ApplicationProbe>();
        ((ApplicationProbe)(object)docs).DocumentationSpaces = [space];
        using var server = SurfaceServer(authorizer, docs);
        using var client = server.GetTestClient();
        using var list = await client.GetAsync("/api/v1/documentation/spaces");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var payload = System.Text.Json.JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        Assert.Empty(payload.RootElement.EnumerateArray());
        Assert.Empty(await audit.GetRecentAsync());
        using var topic = await client.GetAsync("/api/v1/documentation/spaces/secret/topics");
        Assert.Equal(HttpStatusCode.Forbidden, topic.StatusCode);
        Assert.Equal(key, Assert.Single(await audit.GetRecentAsync()).Metadata["resourceKey"]);
        Assert.Equal(2, ((ApplicationProbe)(object)docs).Calls);
    }

    /// <summary>Runtime connection administration is unavailable to read, edit and review roles.</summary>
    [Theory]
    [InlineData("viewer", false)]
    [InlineData("contributor", false)]
    [InlineData("reviewer", false)]
    [InlineData("operator", true)]
    [InlineData("administrator", true)]
    public async Task RuntimeConnectionRequiresOperator(string role, bool allowed)
    {
        var (authorizer, audit) = Authorizer(role);
        var docs = DispatchProxy.Create<IDocumentationInteractionService, ApplicationProbe>();
        var runtime = DispatchProxy.Create<IRuntimeDesignNodeRepository, ApplicationProbe>();
        using var server = SurfaceServer(authorizer, docs, runtime);
        using var response = await server.GetTestClient().PostAsync(
            $"/api/v1/runtime/control-planes/{Guid.NewGuid()}/connect/validate", null);
        Assert.Equal(allowed ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(allowed ? 1 : 0, ((ApplicationProbe)(object)runtime).Calls);
        if (!allowed) Assert.False(Assert.Single(await audit.GetRecentAsync()).Succeeded);
    }

    /// <summary>Runtime health remains callable while unconfigured hosts cannot read protected documentation or node data.</summary>
    [Theory]
    [InlineData("/api/v1/runtime/status", HttpStatusCode.OK)]
    [InlineData("/api/v1/runtime/control-planes/", HttpStatusCode.Forbidden)]
    [InlineData("/api/v1/documentation/spaces", HttpStatusCode.Forbidden)]
    public async Task BareHostOnlyExposesHealth(string path, HttpStatusCode expected)
    {
        var docs = DispatchProxy.Create<IDocumentationInteractionService, ApplicationProbe>();
        var runtime = DispatchProxy.Create<IRuntimeDesignNodeRepository, ApplicationProbe>();
        using var server = SurfaceServer(null, docs, runtime);
        using var response = await server.GetTestClient().GetAsync(path);
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(0, ((ApplicationProbe)(object)docs).Calls + ((ApplicationProbe)(object)runtime).Calls);
    }

    /// <summary>Asset access derives ownership from its persisted version/page/topic before opening the content stream.</summary>
    [Fact]
    public async Task DocumentationAssetCannotBypassSpaceOwnership()
    {
        var space = new KnOwl.Documentation.DocumentationSpace { Key = "secret", Name = "Secret" };
        var key = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.DocumentationSpace, space.Id);
        var (authorizer, audit) = Authorizer("contributor", ownsResource: false, resourceKey: key);
        var docs = DispatchProxy.Create<IDocumentationInteractionService, ApplicationProbe>();
        ((ApplicationProbe)(object)docs).DocumentationSpaces = [space];
        using var server = SurfaceServer(authorizer, docs);
        using var response = await server.GetTestClient().GetAsync($"/docs/assets/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(4, ((ApplicationProbe)(object)docs).Calls);
        Assert.Equal(key, Assert.Single(await audit.GetRecentAsync()).Metadata["resourceKey"]);
    }

    private IHost SurfaceServer(IKnOwlAuthorizer? authorizer, IDocumentationInteractionService docs,
        IRuntimeDesignNodeRepository? runtime = null) => new HostBuilder()
        .ConfigureWebHost(builder => builder.UseTestServer().ConfigureServices(services =>
        {
            services.AddRouting(); services.AddLogging();
            services.AddSingleton(docs);
            services.AddSingleton(runtime ?? DispatchProxy.Create<IRuntimeDesignNodeRepository, ApplicationProbe>());
            services.AddSingleton(DispatchProxy.Create<IRuntimeDesignNodeConnectionService, ApplicationProbe>());
            if (authorizer is not null) services.AddSingleton(authorizer);
        }).Configure(app =>
        {
            app.UseRouting();
            app.UseEndpoints(endpoints =>
            {
                var options = new KnOwlWolfAuthPolicyMapper(new WolfAuthPolicyNameCodec()).ApplyDefaults(new());
                endpoints.MapKnOwlRuntimeApi(options);
                endpoints.MapKnOwlDocumentationApi(options);
            });
        })).Start();

    /// <summary>Records entry to the application boundary and rejects any unexpected business operation.</summary>
    public class ApplicationProbe : DispatchProxy
    {
        /// <summary>Gets or sets the fixture's unfiltered event definitions.</summary>
        public IReadOnlyList<EventDefinition> EventRows { get; set; } = [];
        /// <summary>Gets or sets the fixture's unfiltered command definitions.</summary>
        public IReadOnlyList<CommandDefinition> CommandRows { get; set; } = [];
        /// <summary>Gets or sets persisted schema versions for form catalog visibility tests.</summary>
        public IReadOnlyList<SchemaTypeVersion> SchemaTypeRows { get; set; } = [];
        /// <summary>Gets or sets authoritative artifact records used by release resolution.</summary>
        public IReadOnlyList<ContractArtifact> ArtifactRows { get; set; } = [];
        /// <summary>Gets or sets fully loaded release records used by reference and target checks.</summary>
        public IReadOnlyList<ContractRelease> ReleaseRows { get; set; } = [];
        /// <summary>Gets or sets Runtime records retaining their original definition identifiers.</summary>
        public IReadOnlyList<RuntimeContractArtifact> RuntimeRows { get; set; } = [];
        /// <summary>Gets or sets a stored event version for authoritative-parent lookup tests.</summary>
        public EventVersion? EventVersion { get; set; }
        /// <summary>Gets or sets persisted documentation spaces used by ancestry lookup fixtures.</summary>
        public IReadOnlyList<KnOwl.Documentation.DocumentationSpace> DocumentationSpaces { get; set; } = [];
        /// <summary>Gets the number of application calls made after authorization.</summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            if (targetMethod?.DeclaringType == typeof(IRuntimeContractCatalogService) && targetMethod.Name == "GetAll")
                return Task.FromResult(RuntimeRows);
            if (targetMethod?.DeclaringType == typeof(IRuntimeContractCatalogService) && targetMethod.Name == "GetEvent")
                return Task.FromResult(RuntimeRows.SingleOrDefault(item => item.ArtifactType == ContractArtifactType.Event &&
                    item.ContractKey == (string)args![0]! && item.VersionNumber == (string)args[1]!));
            if (targetMethod?.DeclaringType == typeof(IContractArtifactRepository) && targetMethod.Name == "GetAll")
                return Task.FromResult(ArtifactRows);
            if (targetMethod?.DeclaringType == typeof(IContractArtifactRepository) && targetMethod.Name == "GetById")
                return Task.FromResult(ArtifactRows.SingleOrDefault(item => item.Id == (Guid)args![0]!));
            if (targetMethod?.DeclaringType == typeof(IContractReleaseRepository) && targetMethod.Name == "GetAll")
                return Task.FromResult(ReleaseRows);
            if (targetMethod?.DeclaringType == typeof(IContractReleaseRepository) && targetMethod.Name == "GetById")
                return Task.FromResult(ReleaseRows.SingleOrDefault(item => item.Id == (Guid)args![0]!));
            if (targetMethod?.DeclaringType == typeof(IDocumentationInteractionService) && targetMethod.Name == "GetSpaces")
                return Task.FromResult(DocumentationSpaces);
            if (targetMethod?.DeclaringType == typeof(IDocumentationInteractionService) && targetMethod.Name == "GetPage")
                return Task.FromResult<KnOwl.Documentation.DocumentationPage?>(DocumentationSpaces.Count == 0 ? null :
                    new() { Id = (Guid)args![0]!, TopicId = Guid.Parse("aabbccdd-1111-2222-3333-444455556666") });
            if (targetMethod?.DeclaringType == typeof(IDocumentationInteractionService) && targetMethod.Name == "GetTopic")
                return Task.FromResult<KnOwl.Documentation.DocumentationTopic?>(DocumentationSpaces.Count == 0 ? null :
                    new() { Id = (Guid)args![0]!, SpaceId = DocumentationSpaces[0].Id });
            if (targetMethod?.DeclaringType == typeof(IDocumentationInteractionService) && targetMethod.Name == "GetAsset")
                return Task.FromResult<KnOwl.Documentation.DocumentationAsset?>(DocumentationSpaces.Count == 0 ? null :
                    new() { Id = (Guid)args![0]!, PageVersionId = Guid.Parse("aabbccdd-2222-2222-3333-444455556666") });
            if (targetMethod?.DeclaringType == typeof(IDocumentationInteractionService) && targetMethod.Name == "Render" && args?[0] is Guid versionId)
                return Task.FromResult<RenderedDocumentation?>(DocumentationSpaces.Count == 0 ? null :
                    new(new() { Id = versionId, PageId = Guid.Parse("aabbccdd-3333-2222-3333-444455556666") },
                        new(), "secret", "<p>secret</p>", []));
            if (targetMethod?.DeclaringType == typeof(IEventInteractionService) && targetMethod.Name == "GetAll")
                return Task.FromResult(EventRows);
            if (targetMethod?.DeclaringType == typeof(ICommandInteractionService) && targetMethod.Name == "GetAll")
                return Task.FromResult(CommandRows);
            if (targetMethod?.DeclaringType == typeof(ISchemaTypeInteractionService) && targetMethod.Name == "GetActiveVersions")
                return Task.FromResult(SchemaTypeRows);
            if (targetMethod?.DeclaringType == typeof(IEventInteractionService) && targetMethod.Name == "GetVersionById")
                return Task.FromResult(EventVersion?.Id == (Guid)args![0]! ? EventVersion : null);
            if (targetMethod?.DeclaringType == typeof(IRuntimeDesignNodeRepository) && targetMethod.Name == "GetById")
                return Task.FromResult<RuntimeDesignNode?>(null);
            if (targetMethod?.DeclaringType == typeof(IEventInteractionService) && targetMethod.Name == "GetById")
                return Task.FromResult(EventRows.Count > 0 ? EventRows.SingleOrDefault(item => item.Id == (Guid)args![0]!) :
                    new EventDefinition { Id = (Guid)args![0]!, Key = "owned", Name = "Owned" });
            if (targetMethod?.DeclaringType == typeof(ICommandInteractionService) && targetMethod.Name == "GetById")
                return Task.FromResult(CommandRows.Count > 0 ? CommandRows.SingleOrDefault(item => item.Id == (Guid)args![0]!) :
                    new CommandDefinition { Id = (Guid)args![0]!, Key = "owned", Name = "Owned" });
            throw new InvalidOperationException("Unexpected business operation after authorization.");
        }
    }

    private (IKnOwlAuthorizer Authorizer, WolfAuthInMemoryPersistenceStore Store) Authorizer(string role, string? onlyPermission = null,
        bool? ownsResource = null, string? resourceKey = null)
    {
        var actor = new WolfAuthSubject { SubjectId = "actual-actor", Provider = "test", ExternalUserId = "actual-actor" };
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var store = new WolfAuthInMemoryPersistenceStore([new() { Subject = actor }], [new()
        { AssignmentId = "role", TargetKind = WolfAuthAssignmentTargetKind.Subject, SubjectId = actor.SubjectId,
            GrantKind = onlyPermission is null ? WolfAuthAssignmentGrantKind.Role : WolfAuthAssignmentGrantKind.Permission,
            RoleKey = onlyPermission is null ? new("knowl." + role) : null,
            PermissionKey = onlyPermission is null ? null : new(onlyPermission) }]);
        var ownership = DispatchProxy.Create<IWolfAuthResourceOwnershipStore, OwnershipProbe>();
        var teams = DispatchProxy.Create<IWolfAuthTeamStore, OwnershipProbe>();
        ((OwnershipProbe)(object)ownership).ResourceKey = resourceKey;
        ((OwnershipProbe)(object)teams).IsOwner = ownsResource == true;
        var evaluator = new WolfAuthEvaluator(registry, new WolfAuthEffectiveAccessResolver(store, registry),
            ownershipStore: ownership, teamStore: teams);
        return (new KnOwlWolfAuthAuthorizer(evaluator, new Actors(actor), registry, new() { PolicyVersion = "v1" },
            store, store, NullLogger<KnOwlWolfAuthAuthorizer>.Instance), store);
    }

    /// <summary>Provides fixed directory facts to the real WolfAuth ownership evaluator without implementing its decision algorithm.</summary>
    public class OwnershipProbe : DispatchProxy
    {
        /// <summary>Gets or sets the one resource reserved by this fixture.</summary>
        public string? ResourceKey { get; set; }
        /// <summary>Gets or sets whether the actual actor is a member of the owning team.</summary>
        public bool IsOwner { get; set; }

        /// <inheritdoc />
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            "FindOwnershipAsync" => ValueTask.FromResult<WolfAuthResourceOwnership?>(args?[0]?.ToString() == ResourceKey && ResourceKey is not null
                ? new() { ResourceKey = ResourceKey, TeamKey = "owner-team" } : null),
            "FindTeamAsync" => ValueTask.FromResult<WolfAuthTeam?>(new() { TeamKey = "owner-team", DisplayName = "Owner team" }),
            "GetMembershipsAsync" => ValueTask.FromResult<IReadOnlyList<WolfAuthTeamMembership>>(
                [new() { TeamKey = "owner-team", SubjectId = IsOwner ? "actual-actor" : "another-actor" }]),
            _ => throw new InvalidOperationException("Unexpected ownership directory operation.")
        };
    }

    private IHost Server(Reviews reviews, IKnOwlAuthorizer? authorizer, bool? hostPolicy = null) => new HostBuilder()
        .ConfigureWebHost(builder => builder.UseTestServer()
        .ConfigureServices(services =>
        {
            services.AddRouting(); services.AddLogging();
            services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, Authentication>("test", _ => { });
            services.AddAuthorization(options => options.AddPolicy("legacy-review", policy => policy.RequireAssertion(_ => hostPolicy == true)));
            services.AddSingleton<IContractReviewService>(reviews);
            var events = DispatchProxy.Create<IEventInteractionService, ApplicationProbe>();
            ((ApplicationProbe)(object)events).EventVersion = new()
            { Id = reviews.Item.VersionId, EventDefinitionId = reviews.Item.DefinitionId };
            services.AddSingleton(events);
            if (authorizer is not null) services.AddSingleton(authorizer);
        })
        .Configure(app =>
        {
            app.UseRouting(); app.UseAuthentication(); app.UseAuthorization();
            app.UseEndpoints(endpoints =>
            {
                var options = new KnOwlApiAuthorizationOptions { ReviewsWritePolicy = hostPolicy is null ? null : "legacy-review" };
                new KnOwlWolfAuthPolicyMapper(new WolfAuthPolicyNameCodec()).ApplyDefaults(options);
                endpoints.MapGroup("/api/v1/control-plane").MapKnOwlContractReviews(options);
            });
        })).Start();

    private sealed class Actors(WolfAuthSubject actor) : IWolfAuthCurrentSubjectAccessor
    {
        public ValueTask<WolfAuthSubject?> GetCurrentSubjectAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<WolfAuthSubject?>(actor);
    }
    private sealed class Authentication(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "transport-actor")], Scheme.Name)), Scheme.Name)));
    }
    private sealed class Reviews : IContractReviewService
    {
        public ContractReview Item { get; } = new() { Kind = ContractArtifactType.Event, DefinitionId = Guid.NewGuid(),
            VersionId = Guid.NewGuid(), Decision = ContractReviewDecision.Pending, Revision = 1 };
        public List<ContractReviewSummary> Summaries { get; } = [];
        public int Mutations { get; private set; }
        public int Submissions { get; private set; }
        public Task<ContractReview> Request(ContractArtifactType kind, Guid versionId, ContractReviewOperation operation,
            string actor, CancellationToken cancellationToken = default) { Submissions++; return Task.FromResult(Item); }
        public Task<ContractReview> Act(Guid id, long revision, string action, string actor, string? reason = null,
            CancellationToken cancellationToken = default, string? deploymentVersion = null)
        { Mutations++; Item.Decision = ContractReviewDecision.Approved; return Task.FromResult(Item); }
        public Task<ContractReview?> Get(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<ContractReview?>(Item);
        public Task<ContractReviewPage> Query(ContractReviewQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult(new ContractReviewPage(Summaries.Skip((query.Page - 1) * query.PageSize).Take(query.PageSize).ToArray(),
                Summaries.Count, query.Page, query.PageSize));
    }
}
