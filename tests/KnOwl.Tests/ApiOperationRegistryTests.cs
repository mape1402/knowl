using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.Tests;

public sealed class ApiOperationRegistryTests
{
    [Fact]
    public async Task ManualHttpAndGrpcOperationsPreserveExplicitIdentityAndContracts()
    {
        var database = Guid.NewGuid().ToString();
        using var provider = new ServiceCollection().AddKnOwlControlPlaneStorageEntityFramework(o => o.UseInMemoryDatabase(database)).BuildServiceProvider();
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<KnOwlDbContext>();
        var environment = new RuntimeEnvironment { Code = "test", Name = "Test" };
        db.Add(environment); await db.SaveChangesAsync();
        var parents = scope.ServiceProvider.GetRequiredService<IBoundedContextRegistryRepository>();
        var context = await parents.RegisterBoundedContext("stock", "1", "ops", RegistryLifecycle.Active);
        var service = await parents.RegisterService(context.Id, "inventory", "1", "ops", RegistryLifecycle.Active, [environment.Id]);
        var registry = scope.ServiceProvider.GetRequiredService<IApiOperationRegistryRepository>();
        var request = new ApiOperationContract("command", "reserve", "1");
        var response = new ApiOperationContract("event", "reserved", "2");
        var http = new ApiOperationRegistration(Guid.Empty, service.Id, "reserve", "1", "http", "POST", "/reserve", null, request, response, ["oauth2"]);
        await registry.RegisterOperation(http);
        var grpc = new ApiOperationRegistration(Guid.Empty, service.Id, "lookup", "2", "grpc", null, null, "Inventory/Lookup", null, response, []);
        await registry.RegisterOperation(grpc);
        var read = await registry.GetOperation(service.Id, "reserve", "1");
        Assert.NotNull(read); Assert.Equal(request, read.RequestContract); Assert.Equal(response, read.ResponseContract);
        Assert.Equal(["oauth2"], read.AuthenticationRequirements); Assert.Equal("/reserve", read.HttpPath);
        Assert.Equal("Inventory/Lookup", (await registry.GetOperation(service.Id, "lookup", "2"))?.Rpc);
        Assert.Equal(["lookup", "reserve"], (await registry.ListOperations(service.Id))!.Select(x => x.Key));
        Assert.Null(await registry.ListOperations(Guid.NewGuid()));
        Assert.Null(await registry.GetOperation(service.Id, "reserve", "2"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.RegisterOperation(http));
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.RegisterOperation(http with { ServiceId = Guid.NewGuid() }));
        await Assert.ThrowsAsync<ArgumentException>(() => registry.RegisterOperation(http with { VersionNumber = "" }));
        await Assert.ThrowsAsync<ArgumentException>(() => registry.RegisterOperation(http with { Rpc = "Inventory/Lookup" }));
        await Assert.ThrowsAsync<ArgumentException>(() => registry.RegisterOperation(grpc with { Rpc = "" }));

        var bindings = new Dictionary<string, ApiOperationContract>
        {
            ["#/components/schemas/Reserve"] = request,
            ["#/components/schemas/Result"] = response
        };
        var imported = await registry.ImportOpenApi(service.Id, OpenApiDocument, bindings);
        Assert.Equal(2, imported.Count);
        var post = imported.Single(x => x.Key == "createReservation");
        Assert.Equal("POST", post.HttpMethod); Assert.Equal("3.0", post.VersionNumber);
        Assert.Equal(request, post.RequestContract); Assert.Equal(response, post.ResponseContract);
        Assert.Equal("{\"oauth2\":[\"write\"]}", Assert.Single(post.AuthenticationRequirements));
        Assert.Empty(imported.Single(x => x.Key == "health").AuthenticationRequirements);
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.ImportOpenApi(service.Id, OpenApiDocument, bindings));
        Assert.Equal(4, (await registry.ListOperations(service.Id))!.Count);
        var mixed = OpenApiDocument.Replace("\"createReservation\"", "\"newOperation\"", StringComparison.Ordinal);
        await Assert.ThrowsAsync<InvalidOperationException>(() => registry.ImportOpenApi(service.Id, mixed, bindings));
        Assert.Null(await registry.GetOperation(service.Id, "newOperation", "3.0"));
    }

    [Fact]
    public void OpenApiImportRejectsMissingOrAmbiguousContractBindings()
    {
        var service = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => OpenApiOperationImporter.Parse(service, OpenApiDocument, new Dictionary<string, ApiOperationContract>()));
        var duplicateId = OpenApiDocument.Replace("\"health\"", "\"createReservation\"", StringComparison.Ordinal);
        var bindings = new Dictionary<string, ApiOperationContract>
        {
            ["#/components/schemas/Reserve"] = new("command", "reserve", "1"),
            ["#/components/schemas/Result"] = new("event", "reserved", "2")
        };
        Assert.Throws<InvalidOperationException>(() => OpenApiOperationImporter.Parse(service, duplicateId, bindings));
        Assert.Throws<ArgumentException>(() => OpenApiOperationImporter.Parse(service, "not JSON", bindings));
        Assert.Throws<ArgumentException>(() => OpenApiOperationImporter.Parse(service, """{"openapi":"3.0.3","info":{"version":"1"},"paths":{"/a":{"$ref":"#/paths/~1b"}}}""", bindings));
        const string ambiguous = """
            {
              "openapi":"3.0.3", "info":{"version":"1"},
              "paths":{"/a":{"get":{"operationId":"a", "responses":{
                "200":{"content":{"application/json":{"schema":{"$ref":"#/a"}}}},
                "201":{"content":{"application/json":{"schema":{"$ref":"#/b"}}}}
              }}}}
            }
            """;
        bindings["#/a"] = new("event", "first", "1");
        bindings["#/b"] = new("event", "second", "1");
        Assert.Throws<InvalidOperationException>(() => OpenApiOperationImporter.Parse(service, ambiguous, bindings));
    }

    [Fact]
    public void OpenApiYamlPreservesExplicitVersionAndAuthentication()
    {
        const string yaml = """
            openapi: 3.0.3
            info:
              version: '1.0'
            security:
              - oauth2: [read]
            paths:
              /health:
                get:
                  operationId: health
                  responses:
                    '204':
                      description: ok
            """;
        var operation = Assert.Single(OpenApiOperationImporter.Parse(Guid.NewGuid(), yaml, new Dictionary<string, ApiOperationContract>()));
        Assert.Equal("1.0", operation.VersionNumber);
        Assert.Equal("GET", operation.HttpMethod);
        Assert.Contains("oauth2", Assert.Single(operation.AuthenticationRequirements), StringComparison.Ordinal);
    }

    [Fact]
    public void OpenApiResolvesLocalPathRequestAndResponseReferencesWithoutFetchingRemoteSources()
    {
        const string document = """
            {
              "openapi":"3.0.3", "info":{"version":"1"},
              "paths":{"/orders":{"$ref":"#/components/pathItems/order"}},
              "components":{
                "pathItems":{"order":{"post":{"operationId":"order", "requestBody":{"$ref":"#/components/requestBodies/body"}, "responses":{"200":{"$ref":"#/components/responses/ok"}}}}},
                "requestBodies":{"body":{"content":{"application/json":{"schema":{"$ref":"#/schemas/request"}}}}},
                "responses":{"ok":{"content":{"application/json":{"schema":{"$ref":"#/schemas/response"}}}}}
              }
            }
            """;
        var bindings = new Dictionary<string, ApiOperationContract>
        {
            ["#/schemas/request"] = new("command", "order", "2"),
            ["#/schemas/response"] = new("event", "ordered", "3")
        };
        var operation = Assert.Single(OpenApiOperationImporter.Parse(Guid.NewGuid(), document, bindings));
        Assert.Equal("/orders", operation.HttpPath);
        Assert.Equal(bindings["#/schemas/request"], operation.RequestContract);
        Assert.Equal(bindings["#/schemas/response"], operation.ResponseContract);
        Assert.Throws<ArgumentException>(() => OpenApiOperationImporter.Parse(Guid.NewGuid(), document.Replace("#/components/pathItems/order", "https://example.invalid/path", StringComparison.Ordinal), bindings));
    }

    private const string OpenApiDocument = """
        {
          "openapi":"3.0.3", "info":{"version":"3.0"},
          "security":[{"oauth2":["write"]}],
          "paths":{
            "/reserve":{"post":{"operationId":"createReservation",
              "requestBody":{"content":{"application/json":{"schema":{"$ref":"#/components/schemas/Reserve"}}}},
              "responses":{"200":{"content":{"application/json":{"schema":{"$ref":"#/components/schemas/Result"}}}}}}},
            "/health":{"get":{"operationId":"health","security":[],"responses":{"204":{"description":"ok"}}}}
          }
        }
        """;
}
