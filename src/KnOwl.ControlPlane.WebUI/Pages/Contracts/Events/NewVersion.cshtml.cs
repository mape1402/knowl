using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.WebUI.ButterMorph;
using KnOwl.ControlPlane.WebUI.ContractMetadata;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.WebUI.SchemaTypes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Events;

/// <summary>Creates an unnumbered editable contract draft.</summary>
[KnOwl.WebUI.Shell.KnOwlPageResource(KnOwl.Contracts.Authorization.KnOwlResourceKind.EventDefinition, BoundPropertyName = "EventId")]
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.events.read")]
public class NewVersionModel(
    IEventInteractionService events,
    ISchemaTypeInteractionService schemaTypes,
    IContractFieldMetadataInteractionService metadataFields,
    KnOwl.Contracts.Authorization.IKnOwlAuthorizer? authorizer = null) : PageModel
{
    [BindProperty]
    [Required]
    public Guid EventId { get; set; }

    [BindProperty]
    public VersionInput Input { get; set; } = new();

    [BindProperty]
    [Required]
    public string PayloadSchemaJson { get; set; } = "{\"type\":\"object\",\"properties\":{}}";

    public string EventName { get; private set; } = string.Empty;
    public string SchemaTypesJson { get; private set; } = "[]";
    public string MetadataFieldsJson { get; private set; } = "[]";
    public string ButterMorphContext { get; private set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await events.GetById(id, includeVersions: true, cancellationToken);
        if (entity is null)
        {
            return NotFound();
        }

        EventId = entity.Id;
        EventName = entity.Name;
        ButterMorphContext = KnOwlButterMorphContext.EventVersion(entity.Id);
        var latest = entity.Versions.OrderByDescending(x => x.CreatedAtUtc).FirstOrDefault();
        Input.Version = string.Empty;
        PayloadSchemaJson = latest?.PayloadSchemaJson ?? "{\"type\":\"object\",\"properties\":{}}";
        await LoadCatalogs(cancellationToken);
        return Page();
    }

    [KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.contract-versions.create")]
    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var entity = await events.GetById(EventId, cancellationToken: cancellationToken);
        if (entity is null)
        {
            return NotFound();
        }

        EventName = entity.Name;
        ButterMorphContext = KnOwlButterMorphContext.EventVersion(entity.Id);

        if (!ModelState.IsValid)
        {
            await LoadCatalogs(cancellationToken);
            return Page();
        }

        try
        {
            JsonDocument.Parse(PayloadSchemaJson);
        }
        catch (JsonException)
        {
            ModelState.AddModelError(nameof(PayloadSchemaJson), "The payload schema is not valid JSON.");
            await LoadCatalogs(cancellationToken);
            return Page();
        }

        var now = DateTime.UtcNow;
        var eventVersion = new EventVersion
        {
            VersionNumber = string.Empty,
            PayloadSchemaJson = PayloadSchemaJson,
            Comment = string.IsNullOrWhiteSpace(Input.Comment) ? null : Input.Comment.Trim(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        await events.AddVersion(EventId, eventVersion, cancellationToken);

        return RedirectToPage("/Contracts/Events/Version", new { id = EventId, versionId = eventVersion.Id });
    }

    private async Task LoadCatalogs(CancellationToken cancellationToken)
    {
        SchemaTypesJson = await SchemaTypeCatalog.GetSelectableTypesJsonAsync(schemaTypes, authorizer);
        MetadataFieldsJson = await ContractFieldMetadataCatalog.GetApplicableMetadataJsonAsync(metadataFields, "events", authorizer);
    }

    /// <summary>Captures draft notes; numbering belongs to deployment.</summary>
    public class VersionInput
    {
        [MaxLength(13)]
        [Display(Name = "Version Number")]
        public string Version { get; set; } = string.Empty;

        [MaxLength(1000)]
        [Display(Name = "Version Comment")]
        public string? Comment { get; set; }
    }
}
