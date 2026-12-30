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
using KnOwl.WolfAuth;
using KnOwl.Documentation.Api;
using KnOwl.Documentation.Application;
using KnOwl.Runtime.Api;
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
        var (authorizer, audit) = Authorizer(role);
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
        using var server = Server(reviews, Authorizer("contributor").Authorizer);
        using var client = server.GetTestClient();
        using var response = await client.PostAsJsonAsync($"/api/v1/control-plane/reviews/events/{Guid.NewGuid()}",
            new RequestContractReview(ContractReviewOperation.Publish));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, reviews.Submissions);
        Assert.Equal(0, reviews.Mutations);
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
        using var server = Server(reviews, null, allowed);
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

    /// <summary>Documentation import publishes immediately and therefore requires publication, rather than edit, permission.</summary>
    [Theory]
    [InlineData("viewer", false)]
    [InlineData("contributor", false)]
    [InlineData("reviewer", false)]
    [InlineData("operator", true)]
    [InlineData("administrator", true)]
    public async Task DocumentationImportRequiresPublication(string role, bool allowed)
    {
        var (authorizer, audit) = Authorizer(role);
        var docs = DispatchProxy.Create<IDocumentationInteractionService, ApplicationProbe>();
        using var server = SurfaceServer(authorizer, docs);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("1.0.0"), "versionNumber");
        using var response = await server.GetTestClient().PostAsync(
            $"/api/v1/documentation/pages/{Guid.NewGuid()}/versions", form);
        // An allowed caller reaches the existing missing-file validation; denied callers never enter the handler.
        Assert.Equal(allowed ? HttpStatusCode.BadRequest : HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(0, ((ApplicationProbe)(object)docs).Calls);
        if (!allowed) Assert.False(Assert.Single(await audit.GetRecentAsync()).Succeeded);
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
        /// <summary>Gets the number of application calls made after authorization.</summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            if (targetMethod?.DeclaringType == typeof(IRuntimeDesignNodeRepository) && targetMethod.Name == "GetById")
                return Task.FromResult<RuntimeDesignNode?>(null);
            throw new InvalidOperationException("Unexpected business operation after authorization.");
        }
    }

    private (IKnOwlAuthorizer Authorizer, WolfAuthInMemoryPersistenceStore Store) Authorizer(string role, string? onlyPermission = null)
    {
        var actor = new WolfAuthSubject { SubjectId = "actual-actor", Provider = "test", ExternalUserId = "actual-actor" };
        var registry = new WolfAuthPermissionRegistryBuilder().AddKnOwlPermissions().Build();
        var store = new WolfAuthInMemoryPersistenceStore([new() { Subject = actor }], [new()
        { AssignmentId = "role", TargetKind = WolfAuthAssignmentTargetKind.Subject, SubjectId = actor.SubjectId,
            GrantKind = onlyPermission is null ? WolfAuthAssignmentGrantKind.Role : WolfAuthAssignmentGrantKind.Permission,
            RoleKey = onlyPermission is null ? new("knowl." + role) : null,
            PermissionKey = onlyPermission is null ? null : new(onlyPermission) }]);
        var evaluator = new WolfAuthEvaluator(registry, new WolfAuthEffectiveAccessResolver(store, registry));
        return (new KnOwlWolfAuthAuthorizer(evaluator, new Actors(actor), registry, new() { PolicyVersion = "v1" },
            store, store, NullLogger<KnOwlWolfAuthAuthorizer>.Instance), store);
    }

    private IHost Server(Reviews reviews, IKnOwlAuthorizer? authorizer, bool? hostPolicy = null) => new HostBuilder()
        .ConfigureWebHost(builder => builder.UseTestServer()
        .ConfigureServices(services =>
        {
            services.AddRouting(); services.AddLogging();
            services.AddAuthentication("test").AddScheme<AuthenticationSchemeOptions, Authentication>("test", _ => { });
            services.AddAuthorization(options => options.AddPolicy("legacy-review", policy => policy.RequireAssertion(_ => hostPolicy == true)));
            services.AddSingleton<IContractReviewService>(reviews);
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
        public ContractReview Item { get; } = new() { Decision = ContractReviewDecision.Pending, Revision = 1 };
        public int Mutations { get; private set; }
        public int Submissions { get; private set; }
        public Task<ContractReview> Request(ContractArtifactType kind, Guid versionId, ContractReviewOperation operation,
            string actor, CancellationToken cancellationToken = default) { Submissions++; return Task.FromResult(Item); }
        public Task<ContractReview> Act(Guid id, long revision, string action, string actor, string? reason = null,
            CancellationToken cancellationToken = default, string? deploymentVersion = null)
        { Mutations++; Item.Decision = ContractReviewDecision.Approved; return Task.FromResult(Item); }
        public Task<ContractReview?> Get(Guid id, CancellationToken cancellationToken = default) => Task.FromResult<ContractReview?>(Item);
        public Task<ContractReviewPage> Query(ContractReviewQuery query, CancellationToken cancellationToken = default) => Task.FromResult(new ContractReviewPage([], 0, 1, 20));
    }
}
