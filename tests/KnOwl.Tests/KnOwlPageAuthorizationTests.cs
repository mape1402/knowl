using System.Reflection;
using KnOwl.Contracts.Authorization;
using KnOwl.WebUI.Shell;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.RazorPages.Infrastructure;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Xunit;
using KnOwl.ControlPlane.WebUI.ButterMorph;
using ButterMorph.Web.Razor;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using KnOwl.WolfAuth;

namespace KnOwl.Tests;

/// <summary>Checks page-handler authorization and rendering-only action visibility independently of business behavior.</summary>
public sealed class KnOwlPageAuthorizationTests
{
    /// <summary>Every module page and mutating handler uses a registered canonical permission.</summary>
    [Fact]
    public void PageAndHandlerPermissionsBelongToCatalog()
    {
        var catalog = new KnOwlPermissionCatalog().Permissions.Select(permission => permission.Key.Value).ToHashSet(StringComparer.Ordinal);
        Assembly[] modules = [typeof(KnOwl.ControlPlane.WebUI.Pages.Contracts.Reviews.DetailsModel).Assembly,
            typeof(KnOwl.Runtime.WebUI.Pages.ControlPlanes.IndexModel).Assembly,
            typeof(KnOwl.Documentation.WebUI.Pages.Documentation.IndexModel).Assembly];
        foreach (var type in modules.SelectMany(module => module.GetExportedTypes()).Where(type => typeof(PageModel).IsAssignableFrom(type)))
        {
            var declared = type.GetCustomAttributes<KnOwlPagePermissionAttribute>().ToArray();
            if (type.IsDefined(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), true)) continue;
            Assert.NotEmpty(declared);
            foreach (var permission in declared) Assert.Contains(permission.PermissionKey, catalog);
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var actions = method.GetCustomAttributes<KnOwlPagePermissionAttribute>().ToArray();
                if (method.Name.StartsWith("OnPost", StringComparison.Ordinal)) Assert.NotEmpty(actions);
                foreach (var permission in actions) Assert.Contains(permission.PermissionKey, catalog);
            }
        }
    }

    /// <summary>A readable page does not grant approval, apply, rejection or submission through a direct POST.</summary>
    [Theory]
    [InlineData("approve", "knowl.contract-versions.approve")]
    [InlineData("apply", "knowl.contract-versions.apply")]
    [InlineData("reject", "knowl.contract-versions.reject")]
    [InlineData("abort", "knowl.contract-versions.submit")]
    public async Task PageWriteChecksSpecificAction(string action, string expected)
    {
        var authorizer = new Authorizer("knowl.reviews.read");
        var context = Context(nameof(ReviewPage.OnPostAction), new() { ["action"] = action });
        var called = false;
        await new KnOwlPageAuthorizationFilter(authorizer).OnPageHandlerExecutionAsync(context, () =>
        { called = true; return Task.FromResult(new PageHandlerExecutedContext(new PageContext(context), [], context.HandlerMethod, context.HandlerInstance)); });
        Assert.False(called);
        Assert.Equal(403, Assert.IsType<Microsoft.AspNetCore.Mvc.ObjectResult>(context.Result).StatusCode);
        Assert.Equal(["knowl.reviews.read", expected], authorizer.Requests.Select(request => request.PermissionKey));
        Assert.All(authorizer.Requests, request => Assert.True(request.RecordAttempt));
    }

    /// <summary>Even a fully authorized page requires an explicit permission on a new write handler.</summary>
    [Fact]
    public async Task UndeclaredWriteCannotInheritPageRead()
    {
        var context = Context(nameof(ReviewPage.OnPostUndeclared), []);
        var called = false;
        await new KnOwlPageAuthorizationFilter(new Authorizer("knowl.reviews.read"))
            .OnPageHandlerExecutionAsync(context, () =>
            { called = true; return Task.FromResult(new PageHandlerExecutedContext(new PageContext(context), [], context.HandlerMethod, context.HandlerInstance)); });
        Assert.False(called);
        Assert.NotNull(context.Result);
    }

    /// <summary>An explicitly granted action reaches the handler boundary.</summary>
    [Fact]
    public async Task GrantedActionReachesHandler()
    {
        var context = Context(nameof(ReviewPage.OnPostAction), new() { ["action"] = "approve" });
        var called = false;
        await new KnOwlPageAuthorizationFilter(new Authorizer("knowl.reviews.read", "knowl.contract-versions.approve"))
            .OnPageHandlerExecutionAsync(context, () =>
            { called = true; return Task.FromResult(new PageHandlerExecutedContext(new PageContext(context), [], context.HandlerMethod, context.HandlerInstance)); });
        Assert.True(called);
        Assert.Null(context.Result);
    }

    /// <summary>Missing configuration denies page writes.</summary>
    [Fact]
    public async Task UnconfiguredPageIsDenied()
    {
        var context = Context(nameof(ReviewPage.OnPostAction), new() { ["action"] = "approve" });
        await new KnOwlPageAuthorizationFilter().OnPageHandlerExecutionAsync(context,
            () => throw new InvalidOperationException("A denied handler must not execute."));
        Assert.NotNull(context.Result);
    }

    /// <summary>Visibility checks are cached only within one rendering request and never recorded as command attempts.</summary>
    [Fact]
    public async Task VisibilityIsReadOnlyAndRequestScoped()
    {
        var authorizer = new Authorizer("knowl.events.write");
        var visibility = new KnOwlActionVisibility(authorizer);
        Assert.True(await visibility.CanAsync("knowl.events.write"));
        Assert.True(await visibility.CanAsync("knowl.events.write"));
        Assert.False(Assert.Single(authorizer.Requests).RecordAttempt);
        Assert.True(await new KnOwlActionVisibility(authorizer).CanAsync("knowl.events.write"));
        Assert.Equal(2, authorizer.Requests.Count);
    }

    /// <summary>Missing action metadata stays hidden without querying a provider.</summary>
    [Fact]
    public async Task MissingVisibilityPermissionIsClosed()
    {
        var authorizer = new Authorizer("knowl.events.write");
        Assert.False(await new KnOwlActionVisibility(authorizer).CanAsync(string.Empty));
        Assert.Empty(authorizer.Requests);
    }

    /// <summary>The action tag helper removes denied markup after other helpers and preserves allowed markup.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ActionMarkupUsesEffectivePermission(bool allowed)
    {
        var permission = "knowl.documentation.publish";
        var helper = new KnOwlPermissionTagHelper(new(new Authorizer(allowed ? [permission] : []))) { PermissionKey = permission };
        var output = new TagHelperOutput("button", new() { { "knowl-permission", permission } },
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        output.Content.SetContent("Publish");
        await helper.ProcessAsync(new(new TagHelperAttributeList(), new Dictionary<object, object>(), "action"), output);
        Assert.Equal(int.MaxValue, helper.Order);
        Assert.False(output.Attributes.ContainsName("knowl-permission"));
        Assert.Equal(allowed ? "button" : null, output.TagName);
        Assert.Equal(allowed ? "Publish" : string.Empty, output.Content.GetContent());
    }

    /// <summary>A denied configuration action can retain a readable connection name without remaining interactive.</summary>
    [Fact]
    public async Task DisabledActionRetainsReadableLabel()
    {
        var helper = new KnOwlPermissionTagHelper(new()) { PermissionKey = "knowl.runtime-connections.manage", DisableWhenDenied = true };
        var output = new TagHelperOutput("button", [], (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        output.Content.SetContent("Control Plane node");
        await helper.ProcessAsync(new(new TagHelperAttributeList(), new Dictionary<object, object>(), "node"), output);
        Assert.Equal("button", output.TagName);
        Assert.Equal("Control Plane node", output.Content.GetContent());
        Assert.Equal("disabled", output.Attributes["disabled"].Value);
        Assert.Equal("true", output.Attributes["aria-disabled"].Value);
    }

    /// <summary>A direct designer save cannot bypass the page or API layer and mutate the supplied definition.</summary>
    [Theory]
    [InlineData("event:new:probe")]
    [InlineData("command:new:probe")]
    [InlineData("event-version:new:probe")]
    [InlineData("event-version:edit:probe")]
    public async Task DirectPayloadDesignerSaveIsDeniedBeforeProductAccess(string context)
    {
        var host = new KnOwlPayloadSchemaDesignerHost(null!, null!, null!, null!, null!);
        var request = new ButterMorphPayloadSchemaDesignerSaveRequest { ContextKey = context, Definition = new() { Version = "retained" } };
        await Assert.ThrowsAsync<KnOwlAuthorizationException>(() => host.Save(request));
        Assert.Equal("retained", request.Definition.Version);
    }

    /// <summary>Unconfigured schema, metadata and mapping adapters reject direct access before reaching a repository.</summary>
    [Fact]
    public async Task DirectCatalogDesignerAccessIsDenied()
    {
        await Assert.ThrowsAsync<KnOwlAuthorizationException>(() => new KnOwlSchemaTypeDesignerHost(null!).Load(null!));
        await Assert.ThrowsAsync<KnOwlAuthorizationException>(() => new KnOwlSchemaTypeDesignerHost(null!).Save(null!));
        await Assert.ThrowsAsync<KnOwlAuthorizationException>(() => new KnOwlFieldMetadataDesignerHost(null!).Save(null!));
        await Assert.ThrowsAsync<KnOwlAuthorizationException>(() => new KnOwlLanguageTypeMappingHost(null!, null!, null!).SaveProfile(null!));
    }

    /// <summary>Direct-adapter authorization exceptions become the same generic 403 response used by APIs.</summary>
    [Fact]
    public async Task DesignerDenialIsMappedToForbidden()
    {
        using var host = new HostBuilder().ConfigureWebHost(builder => builder.UseTestServer()
            .ConfigureServices(services => { services.AddRouting(); services.AddLogging(); })
            .Configure(app =>
            {
                app.UseKnOwlAuthorizationErrors();
                app.Run(_ => throw new KnOwlAuthorizationException());
            })).Start();
        using var response = await host.GetTestClient().GetAsync("/designer");
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"code\":\"forbidden\"", body);
        Assert.DoesNotContain(nameof(KnOwlAuthorizationException), body);
    }

    private PageHandlerExecutingContext Context(string method, Dictionary<string, object?> arguments)
    {
        var page = new PageContext { HttpContext = new DefaultHttpContext(), RouteData = new Microsoft.AspNetCore.Routing.RouteData(),
            ActionDescriptor = new CompiledPageActionDescriptor { EndpointMetadata = [] } };
        page.HttpContext.Request.Method = "POST";
        return new(page, [], new HandlerMethodDescriptor { MethodInfo = typeof(ReviewPage).GetMethod(method)!, HttpMethod = "POST" },
            arguments, new ReviewPage());
    }

    [KnOwlPagePermission("knowl.reviews.read")]
    private sealed class ReviewPage
    {
        [KnOwlPagePermission("knowl.contract-versions.review", ReviewAction = true)]
        public void OnPostAction() { }
        public void OnPostUndeclared() { }
    }

    private sealed class Authorizer(params string[] permissions) : IKnOwlAuthorizer
    {
        public List<KnOwlAuthorizationRequest> Requests { get; } = [];
        public ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request, CancellationToken cancellationToken = default)
        {
            Requests.Add(request);
            return ValueTask.FromResult(new KnOwlAuthorizationDecision { IsAllowed = permissions.Contains(request.PermissionKey), Reason = "test-decision" });
        }
    }
}
