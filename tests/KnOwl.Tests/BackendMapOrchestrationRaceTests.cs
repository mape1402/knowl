using System.Net;
using System.Net.Http.Json;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

public sealed class BackendMapOrchestrationRaceTests
{
    [Fact]
    public async Task ConcurrentChildLinkReturnsConflict()
    {
        _ = RegistryRelationalRaceTests.SqliteInitialized.Value;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var interceptor = new ConcurrentChildInsert();
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseSqlite(connection).AddInterceptors(interceptor));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi();
        Guid parentId, childId;
        using (var scope = app.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<KnOwlDbContext>().Database.EnsureCreatedAsync();
            var registry = scope.ServiceProvider.GetRequiredService<IBackendMapOrchestrationRegistry>();
            parentId = (await registry.Register("parent", "1", "team")).Id.Id;
            childId = (await registry.Register("child", "1", "team")).Id.Id;
        }
        await app.StartAsync();
        using var client = app.GetTestClient();
        interceptor.Enabled = true;
        var response = await client.PostAsJsonAsync($"/api/v1/control-plane/registry/map/orchestrations/{parentId}/children", new LinkBackendMapChildRequest(childId));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True(interceptor.Injected);
    }

    [Fact]
    public async Task ConcurrentOrchestrationRegistrationReturnsConflict()
    {
        _ = RegistryRelationalRaceTests.SqliteInitialized.Value;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var interceptor = new ConcurrentInsert();
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseSqlite(connection).AddInterceptors(interceptor));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi();
        using (var scope = app.Services.CreateScope()) await scope.ServiceProvider.GetRequiredService<KnOwlDbContext>().Database.EnsureCreatedAsync();
        await app.StartAsync();
        using var client = app.GetTestClient();
        interceptor.Enabled = true;
        var response = await client.PostAsJsonAsync("/api/v1/control-plane/registry/map/orchestrations", new RegisterBackendMapOrchestrationRequest("order", "1", "team"));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True(interceptor.Injected);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/control-plane/registry/map/orchestration/order/versions/1?ownerTeam=team")).StatusCode);
    }

    private sealed class ConcurrentInsert : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }
        public bool Injected { get; private set; }
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var db = eventData.Context!;
            if (!Enabled) return result;
            var entry = db.ChangeTracker.Entries().SingleOrDefault(x => x.State == EntityState.Added && x.Metadata.ClrType.Name == "BackendMapOrchestrationVersion");
            if (entry is null) return result;
            Enabled = false;
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "INSERT INTO BackendMapOrchestrationVersions ([Id], [Key], [VersionNumber], [OwnerTeam]) VALUES (@id, @key, @version, @owner)";
            foreach (var (name, value) in new[] { ("@id", (object)Guid.NewGuid()), ("@key", entry.Property("Key").CurrentValue!), ("@version", entry.Property("VersionNumber").CurrentValue!), ("@owner", entry.Property("OwnerTeam").CurrentValue!) })
            {
                var parameter = command.CreateParameter(); parameter.ParameterName = name; parameter.Value = value; command.Parameters.Add(parameter);
            }
            await command.ExecuteNonQueryAsync(cancellationToken);
            Injected = true;
            return result;
        }
    }

    private sealed class ConcurrentChildInsert : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }
        public bool Injected { get; private set; }
        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var db = eventData.Context!;
            if (!Enabled) return result;
            var entry = db.ChangeTracker.Entries().SingleOrDefault(x => x.State == EntityState.Added && x.Metadata.ClrType.Name == "BackendMapOrchestrationCall");
            if (entry is null) return result;
            Enabled = false;
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "INSERT INTO BackendMapOrchestrationCalls ([Id], [ParentId], [ChildId]) VALUES (@id, @parent, @child)";
            foreach (var (name, value) in new[] { ("@id", (object)Guid.NewGuid()), ("@parent", entry.Property("ParentId").CurrentValue!), ("@child", entry.Property("ChildId").CurrentValue!) })
            {
                var parameter = command.CreateParameter(); parameter.ParameterName = name; parameter.Value = value; command.Parameters.Add(parameter);
            }
            await command.ExecuteNonQueryAsync(cancellationToken);
            Injected = true;
            return result;
        }
    }
}
