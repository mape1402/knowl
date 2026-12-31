using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.WebUI.ButterMorph;
using KnOwl.ControlPlane.WebUI.ContractMetadata;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.WebUI.SchemaTypes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Commands;

/// <summary>Creates an unnumbered editable contract draft.</summary>
[KnOwl.WebUI.Shell.KnOwlPageResource(KnOwl.Contracts.Authorization.KnOwlResourceKind.CommandDefinition, BoundPropertyName = "CommandId")]
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.commands.read")]
public class NewVersionModel(
    ICommandInteractionService commands,
    ISchemaTypeInteractionService schemaTypes,
    IContractFieldMetadataInteractionService metadataFields,
    KnOwl.Contracts.Authorization.IKnOwlAuthorizer? authorizer = null) : PageModel
{
    [BindProperty]
    [Required]
    public Guid CommandId { get; set; }

    [BindProperty]
    public VersionInput Input { get; set; } = new();

    [BindProperty]
    [Required]
    public string PayloadSchemaJson { get; set; } = "{\"type\":\"object\",\"properties\":{}}";

    [BindProperty]
    public string? ReplyPayloadSchemaJson { get; set; }

    public string CommandName { get; private set; } = string.Empty;
    public string SchemaTypesJson { get; private set; } = "[]";
    public string MetadataFieldsJson { get; private set; } = "[]";
    public string ButterMorphContext { get; private set; } = string.Empty;
    public string ReplyButterMorphContext { get; private set; } = string.Empty;

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await commands.GetById(id, includeVersions: true, cancellationToken);
        if (entity is null)
        {
            return NotFound();
        }

        CommandId = entity.Id;
        CommandName = entity.Name;
        ButterMorphContext = KnOwlButterMorphContext.CommandVersionRequestDraft(entity.Id);
        ReplyButterMorphContext = KnOwlButterMorphContext.CommandVersionReplyDraft(entity.Id);
        var latest = entity.Versions.OrderByDescending(x => x.CreatedAtUtc).FirstOrDefault();
        Input.Version = string.Empty;
        PayloadSchemaJson = latest?.PayloadSchemaJson ?? "{\"type\":\"object\",\"properties\":{}}";
        ReplyPayloadSchemaJson = latest?.ReplyPayloadSchemaJson;
        await LoadCatalogs(cancellationToken);
        return Page();
    }

    [KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.contract-versions.create")]
    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var entity = await commands.GetById(CommandId, cancellationToken: cancellationToken);
        if (entity is null)
        {
            return NotFound();
        }

        CommandName = entity.Name;
        ButterMorphContext = KnOwlButterMorphContext.CommandVersionRequestDraft(entity.Id);
        ReplyButterMorphContext = KnOwlButterMorphContext.CommandVersionReplyDraft(entity.Id);
        if (!ModelState.IsValid)
        {
            await LoadCatalogs(cancellationToken);
            return Page();
        }

        if (!string.IsNullOrWhiteSpace(ReplyPayloadSchemaJson))
        {
            try
            {
                JsonDocument.Parse(ReplyPayloadSchemaJson);
            }
            catch (JsonException)
            {
                ModelState.AddModelError(nameof(ReplyPayloadSchemaJson), "The reply schema is not valid JSON.");
                await LoadCatalogs(cancellationToken);
                return Page();
            }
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
        var commandVersion = new CommandVersion
        {
            VersionNumber = string.Empty,
            PayloadSchemaJson = PayloadSchemaJson,
            ReplyPayloadSchemaJson = string.IsNullOrWhiteSpace(ReplyPayloadSchemaJson) ? null : ReplyPayloadSchemaJson,
            Comment = string.IsNullOrWhiteSpace(Input.Comment) ? null : Input.Comment.Trim(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
        await commands.AddVersion(CommandId, commandVersion, cancellationToken);

        return RedirectToPage("/Contracts/Commands/Version", new { id = CommandId, versionId = commandVersion.Id });
    }

    private async Task LoadCatalogs(CancellationToken cancellationToken)
    {
        SchemaTypesJson = await SchemaTypeCatalog.GetSelectableTypesJsonAsync(schemaTypes, authorizer);
        MetadataFieldsJson = await ContractFieldMetadataCatalog.GetApplicableMetadataJsonAsync(metadataFields, "commands", authorizer);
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
