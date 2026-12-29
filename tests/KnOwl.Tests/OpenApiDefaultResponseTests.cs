using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;

namespace KnOwl.Tests;

public sealed class OpenApiDefaultResponseTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DefaultResponsePreservesItsExplicitContractForJsonAndYaml(bool yaml)
    {
        const string json = """
            {"openapi":"3.0.3","info":{"version":"1"},"paths":{"/orders":{"get":{"operationId":"orders","responses":{"default":{"content":{"application/json":{"schema":{"$ref":"#/schemas/result"}}}}}}}}}
            """;
        const string yamlText = """
            openapi: 3.0.3
            info:
              version: '1'
            paths:
              /orders:
                get:
                  operationId: orders
                  responses:
                    default:
                      content:
                        application/json:
                          schema:
                            $ref: '#/schemas/result'
            """;
        var contract = new ApiOperationContract("event", "ordered", "2");
        var bindings = new Dictionary<string, ApiOperationContract> { ["#/schemas/result"] = contract };
        var operation = Assert.Single(OpenApiOperationImporter.Parse(Guid.NewGuid(), yaml ? yamlText : json, bindings));
        Assert.Equal(contract, operation.ResponseContract);
        Assert.Throws<ArgumentException>(() => OpenApiOperationImporter.Parse(Guid.NewGuid(), yaml ? yamlText : json, new Dictionary<string, ApiOperationContract>()));
    }

    [Fact]
    public void DefaultAndSuccessfulResponseWithDifferentContractsFailRatherThanChoose()
    {
        const string document = """
            {"openapi":"3.0.3","info":{"version":"1"},"paths":{"/orders":{"get":{"operationId":"orders","responses":{
              "200":{"content":{"application/json":{"schema":{"$ref":"#/schemas/ok"}}}},
              "default":{"content":{"application/json":{"schema":{"$ref":"#/schemas/fallback"}}}}
            }}}}}
            """;
        var bindings = new Dictionary<string, ApiOperationContract>
        {
            ["#/schemas/ok"] = new("event", "ordered", "1"),
            ["#/schemas/fallback"] = new("event", "failed", "1")
        };
        Assert.Throws<InvalidOperationException>(() => OpenApiOperationImporter.Parse(Guid.NewGuid(), document, bindings));
    }
}
