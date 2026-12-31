using System.Net;
using KnOwl.Contracts.Auditing;
using KnOwl.Contracts.Authorization;
using KnOwl.ControlPlane.Api;
using KnOwl.Documentation.Api;
using KnOwl.Runtime.Api;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace KnOwl.Tests;

/// <summary>Exercises real host query/export routes without WolfAuth and verifies current resource visibility.</summary>
public sealed class KnOwlAuditApiTests
{
    /// <summary>Every host exposes the same safe projection and excludes another owner's records from query and export.</summary>
    [Theory]
    [InlineData("control-plane")]
    [InlineData("documentation")]
    [InlineData("runtime")]
    public async Task QueryAndExportExcludeInvisibleRoots(string module)
    {
        var store = new KnOwlInMemoryOperationAuditPartition();
        var visibleRoot = $"knowl/event/{Guid.NewGuid():N}";
        var hiddenRoot = $"knowl/event/{Guid.NewGuid():N}";
        var context = new KnOwlAuditContext(); context.Initialize("trusted-writer");
        var writer = new KnOwlOperationAuditWriter(store, context);
        await writer.RecordAsync(new("edit", "event", "visible-id", "knowl.events.read", visibleRoot), "succeeded");
        await writer.RecordAsync(new("edit", "event", "hidden-id", "knowl.events.read", hiddenRoot), "succeeded");
        using var host = Server(store, new VisibleAuthorizer(visibleRoot));
        using var client = host.GetTestClient();
        var path = $"/api/v1/{module}/audit";
        using var query = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, query.StatusCode);
        var json = await query.Content.ReadAsStringAsync();
        Assert.Contains("visible-id", json); Assert.DoesNotContain("hidden-id", json);
        using var export = await client.GetAsync(path + "/export");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
        Assert.Equal("application/json", export.Content.Headers.ContentType?.MediaType);
        Assert.Equal(json, await export.Content.ReadAsStringAsync());
        using var forbidden = await client.GetAsync(path + "?resourceKey=" + Uri.EscapeDataString(hiddenRoot));
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    /// <summary>Host queries reject unbounded exports rather than returning arbitrary history.</summary>
    [Fact]
    public async Task InvalidQueryLimitIsRejected()
    {
        using var host = Server(new KnOwlInMemoryOperationAuditPartition(), new VisibleAuthorizer(null));
        using var response = await host.GetTestClient().GetAsync("/api/v1/runtime/audit?take=1001");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private IHost Server(IKnOwlOperationAuditStore store, IKnOwlAuthorizer authorizer) => new HostBuilder()
        .ConfigureWebHost(builder => builder.UseTestServer().ConfigureServices(services =>
        {
            services.AddRouting(); services.AddLogging();
            services.AddSingleton(store); services.AddSingleton(authorizer);
            services.AddScoped<KnOwlAuditContext>(); services.AddScoped<KnOwlOperationAuditWriter>();
            services.AddScoped<KnOwlAuditBoundary>(); services.AddScoped<KnOwlAuditQueryService>();
        }).Configure(app =>
        {
            app.UseRouting(); app.UseEndpoints(endpoints =>
            {
                endpoints.MapKnOwlControlPlaneApi(); endpoints.MapKnOwlDocumentationApi(); endpoints.MapKnOwlRuntimeApi();
            });
        })).Start();

    private sealed class VisibleAuthorizer(string? root) : IKnOwlAuthorizer
    {
        public ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new KnOwlAuthorizationDecision
            {
                IsAllowed = request.ResourceKey is null || request.ResourceKey == root,
                Reason = "test-current-ownership", ActorId = "operator"
            });
    }
}
