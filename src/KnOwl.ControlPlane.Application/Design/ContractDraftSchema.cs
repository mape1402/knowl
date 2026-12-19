using System.Text.Json;
using System.Text.Json.Nodes;

namespace KnOwl.ControlPlane.Application;

/// <summary>Marks captured schema version metadata as Draft without changing payload fields or validation.</summary>
internal sealed class ContractDraftSchema
{
    internal string Prepare(string json)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject schema) return json;
            var key = schema.Select(x => x.Key).FirstOrDefault(x => string.Equals(x, "version", StringComparison.OrdinalIgnoreCase));
            if (key is null) return json;
            schema[key] = "Draft";
            return schema.ToJsonString();
        }
        catch (JsonException)
        {
            // Snapshot validation remains responsible for reporting invalid schema input.
            return json;
        }
    }
}
