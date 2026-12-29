using System.Net;
using System.Net.Http.Json;
using NativeLibrary = System.Runtime.InteropServices.NativeLibrary;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Core;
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

public sealed class RegistryRelationalRaceTests
{
    internal static readonly Lazy<bool> SqliteInitialized = new(() =>
    {
        if (OperatingSystem.IsLinux())
            NativeLibrary.SetDllImportResolver(typeof(SQLitePCL.SQLite3Provider_sqlite3).Assembly,
                (name, _, _) => name == "sqlite3" && NativeLibrary.TryLoad("libsqlite3.so.0", out var handle) ? handle : IntPtr.Zero);
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_sqlite3());
        return true;
    });

    [Fact]
    public async Task ConcurrentOppositeReplacementsCannotCommitACycle()
    {
        _ = SqliteInitialized.Value;
        var connectionString = $"Data Source=lineage-{Guid.NewGuid():N};Mode=Memory;Cache=Shared;Default Timeout=5;Foreign Keys=True";
        await using var anchor = new SqliteConnection(connectionString); await anchor.OpenAsync();
        using var provider = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(o => o.UseSqlite(connectionString)).BuildServiceProvider();
        Guid first, second;
        using (var setup = provider.CreateScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<KnOwlDbContext>(); await db.Database.EnsureCreatedAsync();
            var environment = new RuntimeEnvironment { Code = "test", Name = "Test" }; db.Add(environment); await db.SaveChangesAsync();
            var registry = setup.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await registry.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
            first = (await registry.RegisterService(context.Id, "stock", "1", "ops", RegistryLifecycle.Active, [environment.Id])).Id;
            second = (await registry.RegisterService(context.Id, "stock", "2", "ops", RegistryLifecycle.Active, [environment.Id])).Id;
        }
        using var gate = new Barrier(2);
        async Task<bool> Attempt(Guid source, Guid replacement)
        {
            using var scope = provider.CreateScope();
            var registry = scope.ServiceProvider.GetRequiredService<IVersionLineageRegistryRepository>();
            gate.SignalAndWait();
            try { await registry.Deprecate(new("service", source), new("service", replacement)); return true; }
            catch (Exception error) when (error is InvalidOperationException or SqliteException or DbUpdateException) { return false; }
        }
        var attempts = await Task.WhenAll(Task.Run(() => Attempt(first, second)), Task.Run(() => Attempt(second, first)));
        Assert.Single(attempts, x => x);
        using var verify = provider.CreateScope();
        var reader = verify.ServiceProvider.GetRequiredService<IVersionLineageRegistry>();
        var firstLineage = await reader.GetLineage(new("service", first));
        var secondLineage = await reader.GetLineage(new("service", second));
        Assert.Equal(1, firstLineage.Deprecations.Count + secondLineage.Deprecations.Count);
    }

    [Fact]
    public async Task RelationalLineageRejectsAReplacementCycle()
    {
        _ = SqliteInitialized.Value;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True"); await connection.OpenAsync();
        using var provider = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(o => o.UseSqlite(connection)).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>(); await db.Database.EnsureCreatedAsync();
        var environment = new RuntimeEnvironment { Code = "test", Name = "Test" }; db.Add(environment); await db.SaveChangesAsync();
        var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
        var context = await registry.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
        var first = await registry.RegisterService(context.Id, "stock", "1", "ops", RegistryLifecycle.Active, [environment.Id]);
        var second = await registry.RegisterService(context.Id, "stock", "2", "ops", RegistryLifecycle.Active, [environment.Id]);
        var lineage = scope.ServiceProvider.GetRequiredService<IVersionLineageRegistryRepository>();
        await lineage.Deprecate(new("service", first.Id), new("service", second.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => lineage.Deprecate(new("service", second.Id), new("service", first.Id)));
        Assert.Single((await lineage.GetLineage(new("service", first.Id))).Deprecations);
    }

    [Fact]
    public async Task ConcurrentMessagingRegistrationReturnsConflict()
    {
        _ = SqliteInitialized.Value;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var interceptor = new RaceInterceptor();
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseSqlite(connection).AddInterceptors(interceptor));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi();
        Guid serviceId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            await db.Database.EnsureCreatedAsync();
            var environment = new RuntimeEnvironment { Code = "test", Name = "Test" }; db.Add(environment);
            db.Events.Add(new KnOwl.ControlPlane.Design.Core.EventDefinition { Key = "updated", Versions = [new EventVersion { VersionNumber = "1" }] });
            await db.SaveChangesAsync();
            var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await registry.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
            serviceId = (await registry.RegisterService(context.Id, "worker", "1", "ops", RegistryLifecycle.Active, [environment.Id])).Id;
        }
        await app.StartAsync();
        using var client = app.GetTestClient();
        interceptor.Mode = "MessagingEndpointVersion";
        var request = new RegisterMessagingRequest("updates", "1", "producer", "topic", "stock.events", "event", "updated", "1", "at-least-once");
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/control-plane/registry/services/{serviceId}/messaging", request)).StatusCode);
        Assert.Equal(1, interceptor.UniqueViolations);
    }

    [Fact]
    public async Task ConcurrentApiOperationRegistrationReturnsConflict()
    {
        _ = SqliteInitialized.Value;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var interceptor = new RaceInterceptor();
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseSqlite(connection).AddInterceptors(interceptor));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi();
        Guid serviceId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            await db.Database.EnsureCreatedAsync();
            var environment = new RuntimeEnvironment { Code = "test", Name = "Test" }; db.Add(environment); await db.SaveChangesAsync();
            var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await registry.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
            serviceId = (await registry.RegisterService(context.Id, "api", "1", "ops", RegistryLifecycle.Active, [environment.Id])).Id;
        }
        await app.StartAsync();
        using var client = app.GetTestClient();
        interceptor.Mode = "ApiOperationVersion";
        var operation = new RegisterApiOperationRequest("health", "1", "http", "GET", "/health", null, null, null, []);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/control-plane/registry/services/{serviceId}/operations", operation)).StatusCode);
        Assert.Equal(1, interceptor.UniqueViolations);
    }

    [Fact]
    public async Task ConcurrentContractFlowRegistrationsReturnConflict()
    {
        _ = SqliteInitialized.Value;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var interceptor = new RaceInterceptor();
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseSqlite(connection).AddInterceptors(interceptor));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi();
        Guid serviceId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            await db.Database.EnsureCreatedAsync();
            var environment = new RuntimeEnvironment { Code = "test", Name = "Test" };
            db.Add(environment);
            db.Events.Add(new KnOwl.ControlPlane.Design.Core.EventDefinition { Key = "updated", Versions = [new EventVersion { VersionNumber = "1" }] });
            await db.SaveChangesAsync();
            var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await registry.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
            serviceId = (await registry.RegisterService(context.Id, "producer", "1", "ops", RegistryLifecycle.Active, [environment.Id])).Id;
        }
        await app.StartAsync();
        using var client = app.GetTestClient();
        const string root = "/api/v1/control-plane/registry/contracts/event/updated/versions/1";
        interceptor.Mode = "ContractFlowParticipant";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(root + "/producer", new ContractFlowServiceRequest(serviceId))).StatusCode);
        interceptor.Mode = "ContractFlowParticipant";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(root + "/consumer-services", new ContractFlowServiceRequest(serviceId))).StatusCode);
        interceptor.Mode = "ContractFlowParticipant";
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(root + "/consumer-orchestrations", new ContractFlowOrchestrationRequest("reserve", "2"))).StatusCode);
        Assert.Equal(3, interceptor.UniqueViolations);
    }

    [Fact]
    public async Task ConcurrentUniqueIndexLosersReturnConflictForContextServiceAndContractOwner()
    {
        _ = SqliteInitialized.Value;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var interceptor = new RaceInterceptor();
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseSqlite(connection).AddInterceptors(interceptor));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi();
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
            await db.Database.EnsureCreatedAsync();
            db.RuntimeEnvironments.Add(new RuntimeEnvironment { Code = "test", Name = "Test" });
            db.Events.Add(new KnOwl.ControlPlane.Design.Core.EventDefinition { Key = "stock-adjusted", Versions = [new EventVersion { VersionNumber = "1.0.0" }] });
            await db.SaveChangesAsync();
        }
        await app.StartAsync();
        using var client = app.GetTestClient(); const string root = "/api/v1/control-plane/registry";
        interceptor.Mode = "BoundedContextVersion";
        var response = await client.PostAsJsonAsync(root + "/contexts", new RegisterContextRequest("stock", "1.0.0", "ops", RegistryLifecycle.Active));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode); Assert.Equal(1, interceptor.UniqueViolations);
        Guid contextId, environmentId;
        await using (var scope = app.Services.CreateAsyncScope())
        {
            var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistry>();
            contextId = (await registry.GetBoundedContext("stock", "1.0.0"))!.Id;
            environmentId = (await scope.ServiceProvider.GetRequiredService<KnOwlDbContext>().RuntimeEnvironments.SingleAsync()).Id;
        }
        interceptor.Mode = "ServiceVersion";
        response = await client.PostAsJsonAsync($"{root}/contexts/{contextId}/services", new RegisterServiceRequest("ledger", "1.0.0", "team", RegistryLifecycle.Active, [environmentId]));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode); Assert.Equal(2, interceptor.UniqueViolations);
        Guid serviceId;
        await using (var scope = app.Services.CreateAsyncScope())
            serviceId = (await scope.ServiceProvider.GetRequiredService<IBoundedContextRegistry>().GetService(contextId, "ledger", "1.0.0"))!.Id;
        interceptor.Mode = "ContractOwnerAssignment";
        response = await client.PostAsJsonAsync(root + "/contracts/event/stock-adjusted/versions/1.0.0/owner", new AssignContractOwnerRequest(contextId, serviceId));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode); Assert.Equal(3, interceptor.UniqueViolations);
    }

    [Fact]
    public async Task ForeignKeyFailureIsNotTranslatedIntoDuplicateConflict()
    {
        _ = SqliteInitialized.Value;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True"); await connection.OpenAsync();
        var interceptor = new RaceInterceptor();
        using var provider = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(o => o.UseSqlite(connection).AddInterceptors(interceptor)).BuildServiceProvider();
        using var scope = provider.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        await db.Database.EnsureCreatedAsync();
        var environment = new RuntimeEnvironment { Code = "test", Name = "Test" }; db.Add(environment); await db.SaveChangesAsync();
        var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
        var context = await registry.RegisterBoundedContext("stock", "1.0.0", "ops", RegistryLifecycle.Active);
        interceptor.Mode = "DeleteContext";
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => registry.RegisterService(context.Id, "ledger", "1.0.0", "team", RegistryLifecycle.Active, [environment.Id]));
        Assert.Equal(787, Assert.IsType<SqliteException>(error.InnerException).SqliteExtendedErrorCode);
    }

    private sealed class RaceInterceptor : SaveChangesInterceptor
    {
        public string? Mode { get; set; }
        public int UniqueViolations { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var db = eventData.Context!;
            var type = Mode == "DeleteContext" ? "ServiceVersion" : Mode;
            var entry = db.ChangeTracker.Entries().SingleOrDefault(x => x.State == EntityState.Added && x.Metadata.ClrType.Name == type);
            if (entry is null) return result;
            var mode = Mode; Mode = null;
            await using var command = db.Database.GetDbConnection().CreateCommand();
            if (mode == "DeleteContext")
            {
                command.CommandText = "DELETE FROM BoundedContextVersions WHERE Id = @context";
                var parameter = command.CreateParameter(); parameter.ParameterName = "@context"; parameter.Value = entry.Property("BoundedContextId").CurrentValue!; command.Parameters.Add(parameter);
            }
            else
            {
                var columns = mode switch
                {
                    "BoundedContextVersion" => new[] { "Id", "Key", "VersionNumber", "OwnerTeam", "Lifecycle" },
                    "ServiceVersion" => new[] { "Id", "BoundedContextId", "Key", "VersionNumber", "OwnerTeam", "Lifecycle" },
                    "ContractOwnerAssignment" => new[] { "Id", "ContractType", "ContractVersionId", "EventVersionId", "CommandVersionId", "BoundedContextId", "ServiceId" },
                    "ContractFlowParticipant" => new[] { "Id", "ContractType", "ContractVersionId", "EventVersionId", "CommandVersionId", "Role", "ServiceId", "OrchestrationKey", "OrchestrationVersion" },
                    "ApiOperationVersion" => new[] { "Id", "ServiceId", "Key", "VersionNumber", "Transport", "HttpMethod", "HttpPath", "Rpc", "RequestContractJson", "ResponseContractJson", "AuthenticationRequirementsJson" },
                    "MessagingEndpointVersion" => new[] { "Id", "ServiceId", "Key", "VersionNumber", "Role", "ChannelKind", "ChannelName", "ContractType", "ContractVersionId", "EventVersionId", "CommandVersionId", "ContractKey", "ContractVersion", "DeliverySemantics" },
                    _ => throw new InvalidOperationException()
                };
                var table = mode switch { "BoundedContextVersion" => "BoundedContextVersions", "ServiceVersion" => "ServiceVersions", "ContractFlowParticipant" => "ContractFlowParticipants", "ApiOperationVersion" => "ApiOperationVersions", "MessagingEndpointVersion" => "MessagingEndpointVersions", _ => "ContractOwnerAssignments" };
                command.CommandText = $"INSERT INTO {table} ({string.Join(",", columns.Select(x => $"[{x}]"))}) VALUES ({string.Join(",", columns.Select((_, i) => $"@p{i}"))})";
                for (var i = 0; i < columns.Length; i++)
                {
                    var value = columns[i] == "Id" ? Guid.NewGuid() : entry.Property(columns[i]).CurrentValue;
                    if (value is Enum) value = value.ToString();
                    var parameter = command.CreateParameter(); parameter.ParameterName = $"@p{i}"; parameter.Value = value ?? DBNull.Value; command.Parameters.Add(parameter);
                }
                UniqueViolations++;
            }
            await command.ExecuteNonQueryAsync(cancellationToken);
            return result;
        }
    }
}
