using System.Text.Encodings.Web;
using System.Text.Json;
using KnOwl.Runtime.Core;
using KnOwl.Contracts.Artifacts;
using KnOwl.Runtime.Application.Catalog;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using KnOwl.Contracts.Authorization;

namespace KnOwl.Runtime.WebUI.Pages.Artifacts;

/// <summary>
/// Shows one runtime artifact and its immutable payload schema snapshot.
/// </summary>
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.runtime-artifacts.read")]
public sealed class ViewModel(IRuntimeContractCatalogService catalog, IKnOwlAuthorizer? authorizer = null) : PageModel
{
    /// <summary>
    /// Gets the artifact being displayed.
    /// </summary>
    public RuntimeContractArtifact? Artifact { get; private set; }

    /// <summary>
    /// Gets the formatted payload schema JSON.
    /// </summary>
    public string PrettyPayloadSchemaJson { get; private set; } = "{}";

    /// <summary>
    /// Gets the REST endpoint for the exact artifact version.
    /// </summary>
    public string ExactEndpoint { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the REST endpoint for the deployed artifact catalog.
    /// </summary>
    public string CatalogEndpoint { get; private set; } = string.Empty;

    /// <summary>
    /// Loads artifact details by runtime artifact id.
    /// </summary>
    public async Task<IActionResult> OnGet(Guid id, CancellationToken cancellationToken)
    {
        var artifact = (await catalog.GetAll(cancellationToken)).FirstOrDefault(x => x.Id == id);
        if (artifact is null)
        {
            return Page();
        }
        var decision = await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer()).CheckAsync(
            [new KnOwlOperationRequirement("knowl.runtime-artifacts.read")
                .WithResource(_ => new KnOwlResourceKeyFactory().Create(artifact.ArtifactType, artifact.DefinitionId))], [], cancellationToken);
        if (!decision.IsAllowed) return StatusCode(403);
        Artifact = artifact;

        PrettyPayloadSchemaJson = FormatJson(Artifact.PayloadSchemaJson);
        var typeSegment = Artifact.ArtifactType == ContractArtifactType.Event ? "events" : "commands";
        var contractKey = Uri.EscapeDataString(Artifact.ContractKey);
        var version = Uri.EscapeDataString(Artifact.VersionNumber);
        var pathBase = HttpContext?.Request.PathBase.Value ?? string.Empty;
        ExactEndpoint = $"{pathBase}/runtime/contracts/{typeSegment}/{contractKey}/versions/{version}";
        CatalogEndpoint = $"{pathBase}/runtime/contracts/artifacts";

        return Page();
    }

    private static string FormatJson(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(
                document.RootElement,
                new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                });
        }
        catch (JsonException)
        {
            return json;
        }
    }
}
