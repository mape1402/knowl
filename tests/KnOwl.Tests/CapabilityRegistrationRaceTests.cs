using System.Net;
using System.Net.Http.Json;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Api;
using KnOwl.ControlPlane.Api.Contracts;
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

public sealed class CapabilityRegistrationRaceTests
{
    [Fact]
    public async Task ConcurrentCapabilityAndProviderInsertsReturnConflict()
    {
        _ = RegistryRelationalRaceTests.SqliteInitialized.Value;
        await using var connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await connection.OpenAsync();
        var interceptor = new ConcurrentInsert();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddKnOwlControlPlaneStorageEntityFramework(o => o.UseSqlite(connection).AddInterceptors(interceptor));
        await using var app = builder.Build(); app.MapKnOwlControlPlaneApi();
        Guid serviceId;
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>(); await db.Database.EnsureCreatedAsync();
            var environment = new RuntimeEnvironment { Code = "test", Name = "Test" }; db.Add(environment); await db.SaveChangesAsync();
            var registry = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
            var context = await registry.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
            serviceId = (await registry.RegisterService(context.Id, "orders", "1", "team", RegistryLifecycle.Active, [environment.Id])).Id;
        }
        await app.StartAsync();
        using var client = app.GetTestClient();
        const string basePath = "/api/v1/control-plane/registry/capabilities";
        interceptor.Mode = "CapabilityVersion";
        var response = await client.PostAsJsonAsync(basePath, new RegisterCapabilityRequest("reserve", "1", "product", "stable"));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(1, interceptor.Injected);
        var capability = await client.GetFromJsonAsync<CapabilityRegistration>(basePath + "/reserve/versions/1");
        Assert.NotNull(capability);
        interceptor.Mode = "CapabilityProvider";
        response = await client.PostAsJsonAsync($"{basePath}/{capability.Id}/providers", new AddCapabilityProviderRequest(serviceId));
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(2, interceptor.Injected);
        capability = await client.GetFromJsonAsync<CapabilityRegistration>(basePath + "/reserve/versions/1");
        Assert.NotNull(capability);
        Assert.Equal(serviceId, Assert.Single(capability.Providers).Id);
    }

    private sealed class ConcurrentInsert : SaveChangesInterceptor
    {
        public string? Mode { get; set; }
        public int Injected { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var db = eventData.Context!;
            var entry = db.ChangeTracker.Entries().SingleOrDefault(x => x.State == EntityState.Added && x.Metadata.ClrType.Name == Mode);
            if (entry is null) return result;
            var mode = Mode; Mode = null;
            var columns = mode == "CapabilityVersion" ? new[] { "Id", "Key", "VersionNumber", "OwnerTeam", "Maturity" } : new[] { "Id", "CapabilityId", "ServiceId" };
            var table = mode == "CapabilityVersion" ? "CapabilityVersions" : "CapabilityProviders";
            await using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"INSERT INTO {table} ({string.Join(",", columns.Select(x => $"[{x}]"))}) VALUES ({string.Join(",", columns.Select((_, i) => $"@p{i}"))})";
            for (var i = 0; i < columns.Length; i++)
            {
                var parameter = command.CreateParameter(); parameter.ParameterName = $"@p{i}";
                parameter.Value = columns[i] == "Id" ? Guid.NewGuid() : entry.Property(columns[i]).CurrentValue!;
                command.Parameters.Add(parameter);
            }
            await command.ExecuteNonQueryAsync(cancellationToken);
            Injected++;
            return result;
        }
    }
}
