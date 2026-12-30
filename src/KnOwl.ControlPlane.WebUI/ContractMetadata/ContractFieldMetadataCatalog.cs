using System.Text.Json;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.WebUI.ButterMorph;
using KnOwl.Contracts.Authorization;

namespace KnOwl.ControlPlane.WebUI.ContractMetadata;

/// <summary>Builds contract form metadata choices from visible persisted field roots.</summary>
public static class ContractFieldMetadataCatalog
{
    public static readonly string[] DataTypes = ["string", "number", "integer", "boolean", "date"];
    public static readonly string[] Sections = ["events", "commands"];

    /// <summary>Serializes applicable metadata after ownership filtering.</summary>
    public static async Task<string> GetApplicableMetadataJsonAsync(IContractFieldMetadataInteractionService metadataFields, string section,
        IKnOwlAuthorizer? authorizer = null)
    {
        var normalizedSection = section.Trim().ToLowerInvariant();
        var definitions = await new KnOwlResourceVisibility(authorizer).FilterAsync(await metadataFields.GetActive(),
            KnOwlResourceKind.MetadataField, "knowl.metadata.read", field => field.Id);

        var applicable = definitions
            .Select(x => new
            {
                Entity = x,
                Version = x.Versions
                    .Where(version => version.IsActive)
                    .OrderByDescending(version => version.CreatedAtUtc)
                    .FirstOrDefault()
            })
            .Where(x => x.Version is not null)
            .Select(x => new
            {
                x.Entity,
                Definition = KnOwlButterMorphDefinitionMapper.ToDefinition(x.Entity, x.Version!)
            })
            .Where(x => AppliesToContractSection(x.Definition.AppliesTo, normalizedSection))
            .Select(x => new SelectableMetadataField(
                x.Entity.Id,
                x.Definition.Name,
                x.Definition.Key,
                x.Definition.Description,
                x.Definition.DataType,
                x.Definition.IsRequired,
                x.Definition.Validation ?? new Dictionary<string, JsonElement>()))
            .ToList();

        return JsonSerializer.Serialize(applicable, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
    }

    public static IReadOnlyList<string> ParseAppliesTo(string? appliesToJson)
    {
        try
        {
            var values = JsonSerializer.Deserialize<List<string>>(appliesToJson ?? "[]") ?? [];
            return values
                .Select(x => x.Trim().ToLowerInvariant())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct()
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static bool AppliesToContractSection(IReadOnlyCollection<string> scopes, string normalizedSection)
    {
        if (scopes.Count == 0)
        {
            return true;
        }

        if (scopes.Contains(normalizedSection, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        return scopes.Contains("Field", StringComparer.OrdinalIgnoreCase);
    }

    public sealed record SelectableMetadataField(
        Guid Id,
        string Name,
        string Key,
        string? Description,
        string DataType,
        bool IsRequired,
        object Validation);
}
