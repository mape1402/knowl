using System.Text.Json;
using System.Text.Json.Nodes;
using ButterMorph.SchemaDesign;
using ButterMorph.Web.Razor;

namespace KnOwl.ControlPlane.WebUI.ButterMorph;

/// <summary>Adapts catalog definitions for the native read-only ButterMorph schema viewer.</summary>
internal sealed class KnOwlCatalogSchemaViewer
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static ButterMorphPayloadSchemaViewerLoadResult ForType(SchemaTypeDefinition definition)
    {
        var value = JsonNode.Parse(string.IsNullOrWhiteSpace(definition.JsonSchema) ? "{}" : definition.JsonSchema);
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { ["value"] = value?.DeepClone() },
            // The viewer explores a value of this type; retain its complete original schema for inspection/export.
            ["x-data-type-schema"] = value?.DeepClone()
        };
        if (value is JsonObject original)
            foreach (var key in new[] { "$defs", "definitions" })
                if (original[key] is { } definitions) schema[key] = definitions.DeepClone();
        return new()
        {
            Definition = Identity(definition.Key, definition.Name, definition.Description, definition.Version, definition.Comment),
            JsonSchema = schema.ToJsonString()
        };
    }

    internal static ButterMorphPayloadSchemaViewerLoadResult ForField(CustomFieldDefinition definition)
    {
        var value = ValueSchema(definition.DataType, definition.ChildrenDefinition);
        value["description"] = definition.Description;
        foreach (var constraint in definition.Validation ?? new Dictionary<string, JsonElement>())
            value[constraint.Key] = JsonNode.Parse(constraint.Value.GetRawText());
        if (definition.DataType == "array")
            value["items"] = ValueSchema(definition.ArrayItemDataType, definition.ArrayItemDefinition);
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject { [definition.Key] = value },
            ["metadata"] = new JsonObject
            {
                ["Applies to"] = string.Join(", ", definition.AppliesTo),
                ["Active"] = definition.IsActive ? "Yes" : "No"
            },
            // Retain the complete source definition, including custom extensions, in the viewer's JSON surface.
            ["x-custom-field-definition"] = JsonSerializer.SerializeToNode(definition, JsonOptions)
        };
        if (definition.IsRequired) schema["required"] = new JsonArray(JsonValue.Create(definition.Key));
        return new()
        {
            Definition = Identity(definition.Key, definition.Name, definition.Description, definition.Version, definition.VersionComment),
            JsonSchema = schema.ToJsonString()
        };
    }

    private static PayloadSchemaDefinition Identity(string key, string name, string description, string version, string comment)
        => new() { Key = key, Name = name, Description = description, Version = version, VersionComment = comment };

    private static JsonObject ValueSchema(string? type, JsonElement shape)
    {
        var result = new JsonObject { ["type"] = string.IsNullOrWhiteSpace(type) ? "string" : type };
        if (shape.ValueKind == JsonValueKind.Object)
        {
            var document = JsonNode.Parse(shape.GetRawText())!.AsObject();
            if (document.ContainsKey("type") || document.ContainsKey("properties"))
                foreach (var property in document) result[property.Key] = property.Value?.DeepClone();
            else if (type == "object") result["properties"] = document;
        }
        return result;
    }
}
