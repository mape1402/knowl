using System.Text.Json;
using KnOwl.Contracts.Registry;
using YamlDotNet.Serialization;

namespace KnOwl.ControlPlane.Registry;

/// <summary>Extracts exact operation identities from an OpenAPI JSON or YAML document without resolving remote references.</summary>
public static class OpenApiOperationImporter
{
    private static readonly HashSet<string> Methods = new(StringComparer.OrdinalIgnoreCase)
        { "get", "put", "post", "delete", "options", "head", "patch", "trace" };

    /// <summary>Contract bindings map schema references (or operationId:request/response for inline schemas) to explicit versioned contracts.</summary>
    public static IReadOnlyList<ApiOperationRegistration> Parse(Guid serviceId, string documentText, IReadOnlyDictionary<string, ApiOperationContract> contractBindings)
    {
        if (serviceId == Guid.Empty) throw new ArgumentException("Specify an owning service version.", nameof(serviceId));
        ArgumentNullException.ThrowIfNull(contractBindings);
        if (string.IsNullOrWhiteSpace(documentText)) throw new ArgumentException("Specify an OpenAPI document.", nameof(documentText));
        JsonDocument document;
        try { document = JsonDocument.Parse(documentText); }
        catch (JsonException)
        {
            try
            {
                var yaml = new DeserializerBuilder().Build().Deserialize<object>(documentText);
                var json = new SerializerBuilder().JsonCompatible().Build().Serialize(yaml);
                document = JsonDocument.Parse(json);
            }
            catch (Exception error) when (error is YamlDotNet.Core.YamlException or JsonException or InvalidOperationException)
            { throw new ArgumentException("Invalid OpenAPI JSON or YAML document.", nameof(documentText), error); }
        }
        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("openapi", out var openapi) || openapi.ValueKind != JsonValueKind.String || !openapi.GetString()!.StartsWith("3.", StringComparison.Ordinal))
                throw new ArgumentException("An OpenAPI 3.x document is required.");
            if (!root.TryGetProperty("info", out var info) || info.ValueKind != JsonValueKind.Object ||
                !info.TryGetProperty("version", out var versionNode) || versionNode.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(versionNode.GetString()))
                throw new ArgumentException("The OpenAPI document must specify info.version.");
            var version = versionNode.GetString()!;
            if (!root.TryGetProperty("paths", out var paths) || paths.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("The OpenAPI document must contain paths.");
            var results = new List<ApiOperationRegistration>();
            var identities = new HashSet<string>(StringComparer.Ordinal);
            foreach (var path in paths.EnumerateObject())
            {
                if (!path.Name.StartsWith('/')) throw new ArgumentException("Every OpenAPI path must be absolute.");
                var pathItem = ResolveLocalReference(root, path.Value);
                if (pathItem.ValueKind != JsonValueKind.Object) throw new ArgumentException("Every path must be an OpenAPI path object.");
                foreach (var property in pathItem.EnumerateObject())
                {
                    if (!Methods.Contains(property.Name)) continue;
                    var operation = property.Value;
                    if (operation.ValueKind != JsonValueKind.Object || !operation.TryGetProperty("operationId", out var id) || id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString()))
                        throw new ArgumentException("Every imported operation must specify operationId.");
                    var key = id.GetString()!;
                    if (!identities.Add(key)) throw new InvalidOperationException($"Duplicate operationId '{key}' in the document.");
                    var requestSchemas = new List<JsonElement>();
                    if (operation.TryGetProperty("requestBody", out var requestBody)) CollectSchemas(root, requestBody, requestSchemas);
                    var responseSchemas = new List<JsonElement>();
                    if (!operation.TryGetProperty("responses", out var responses) || responses.ValueKind != JsonValueKind.Object)
                        throw new ArgumentException($"Operation '{key}' must specify responses.");
                    foreach (var response in responses.EnumerateObject().Where(x => x.Name == "default" || (x.Name.Length == 3 && x.Name[0] == '2'))) CollectSchemas(root, response.Value, responseSchemas);
                    var request = ResolveContract(requestSchemas, key + ":request", contractBindings);
                    var responseContract = ResolveContract(responseSchemas, key + ":response", contractBindings);
                    var security = operation.TryGetProperty("security", out var ownSecurity) ? ownSecurity : root.TryGetProperty("security", out var inherited) ? inherited : default;
                    if (security.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Array)) throw new ArgumentException("OpenAPI security must be an array.");
                    var auth = security.ValueKind == JsonValueKind.Array ? security.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.Object ? x.GetRawText() : throw new ArgumentException("Every security requirement must be an object.")).ToArray() : [];
                    results.Add(new(Guid.Empty, serviceId, key, version, "http", property.Name.ToUpperInvariant(), path.Name, null, request, responseContract, auth));
                }
            }
            if (results.Count == 0) throw new ArgumentException("The document contains no HTTP operations.");
            return results.AsReadOnly();
        }
    }

    private static void CollectSchemas(JsonElement root, JsonElement contentOwner, List<JsonElement> schemas)
    {
        contentOwner = ResolveLocalReference(root, contentOwner);
        if (contentOwner.ValueKind != JsonValueKind.Object) throw new ArgumentException("OpenAPI request and response entries must be objects.");
        if (!contentOwner.TryGetProperty("content", out var content)) return;
        if (content.ValueKind != JsonValueKind.Object) throw new ArgumentException("OpenAPI content must be an object.");
        foreach (var media in content.EnumerateObject())
        {
            if (media.Value.ValueKind != JsonValueKind.Object) throw new ArgumentException("OpenAPI media type must be an object.");
            if (media.Value.TryGetProperty("schema", out var schema)) schemas.Add(schema);
        }
    }

    private static JsonElement ResolveLocalReference(JsonElement root, JsonElement value)
    {
        var visited = new HashSet<string>(StringComparer.Ordinal);
        while (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$ref", out var reference))
        {
            if (reference.ValueKind != JsonValueKind.String || reference.GetString() is not { } path || !path.StartsWith("#/", StringComparison.Ordinal))
                throw new ArgumentException("Only local OpenAPI references can be resolved during import.");
            if (!visited.Add(path)) throw new ArgumentException("Circular OpenAPI reference.");
            value = root;
            foreach (var part in path[2..].Split('/'))
            {
                var key = part.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
                if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(key, out var next))
                    throw new ArgumentException("OpenAPI reference does not exist.");
                value = next;
            }
        }
        return value;
    }

    private static ApiOperationContract? ResolveContract(IEnumerable<JsonElement> schemas, string inlineKey, IReadOnlyDictionary<string, ApiOperationContract> bindings)
    {
        var contracts = new HashSet<ApiOperationContract>();
        foreach (var schema in schemas)
        {
            if (schema.ValueKind != JsonValueKind.Object) throw new ArgumentException("OpenAPI schema must be an object.");
            var bindingKey = schema.TryGetProperty("$ref", out var reference)
                ? reference.ValueKind == JsonValueKind.String ? reference.GetString()! : throw new ArgumentException("A schema reference must be a string.")
                : inlineKey;
            if (!bindings.TryGetValue(bindingKey, out var contract) || contract is null)
                throw new ArgumentException($"An explicit versioned contract binding is required for '{bindingKey}'.");
            contracts.Add(contract);
        }
        if (contracts.Count > 1) throw new InvalidOperationException($"Multiple contracts are specified for '{inlineKey}'; no contract was selected.");
        return contracts.SingleOrDefault();
    }
}
