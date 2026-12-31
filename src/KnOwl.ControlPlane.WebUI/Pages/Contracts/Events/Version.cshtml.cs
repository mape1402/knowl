using System.Text.Json;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Application.Distribution.Artifacts;
using KnOwl.ControlPlane.Design.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Events;

/// <summary>Displays contract version content and its guarded review entry points.</summary>
[KnOwl.WebUI.Shell.KnOwlPageResource(KnOwl.Contracts.Authorization.KnOwlResourceKind.EventDefinition)]
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.events.read")]
public class VersionModel(
    IEventInteractionService events,
    IContractVersionPromotionService promotion,
    IContractArtifactBuilder artifactBuilder, IContractReviewService? reviews = null) : PageModel
{
    public EventDefinition? Event { get; private set; }
    public EventVersion? Version { get; private set; }
    public string FormattedPayloadSchemaJson { get; private set; } = "{}";
    public IReadOnlyCollection<ContractVersionStatus> AllowedTargets { get; private set; } = [];

    public IReadOnlyList<ContractReviewSummary> ReviewHistory { get; private set; } = [];

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(Guid id, Guid versionId, CancellationToken cancellationToken)
    {
        var result = await Load(id, versionId, cancellationToken);
        return result ?? Page();
    }

    [KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.contract-versions.promote", LifecycleTransition = true)]
    public async Task<IActionResult> OnPostTransitionAsync(Guid id, Guid versionId, ContractVersionStatus targetStatus, CancellationToken cancellationToken)
    {
        var loaded = await Load(id, versionId, cancellationToken);
        if (loaded is not null) return loaded;
        try
        {
            await promotion.TransitionEventVersion(versionId, targetStatus, cancellationToken);
            if (targetStatus == ContractVersionStatus.Deployed)
            {
                var artifact = await artifactBuilder.BuildEventArtifact(versionId, cancellationToken);
                StatusMessage = $"Version transitioned to {targetStatus}. Artifact generated: {artifact.ContractKey}@{artifact.VersionNumber}.";
            }
            else
            {
                StatusMessage = $"Version transitioned to {targetStatus}.";
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException)
        {
            StatusMessage = ex.Message;
        }

        return RedirectToPage(new { id, versionId });
    }

    [KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.contract-versions.submit")]
    public async Task<IActionResult> OnPostRequestReviewAsync(Guid id, Guid versionId, ContractReviewOperation operation, CancellationToken cancellationToken)
    {
        var loaded = await Load(id, versionId, cancellationToken);
        if (loaded is not null) return loaded;
        if (reviews is null) throw new InvalidOperationException("Contract Reviews is not registered.");
        if (Version!.ActiveReviewId is { } active) return RedirectToPage("/Contracts/Reviews/Details", new { id = active });
        try
        {
            var review = await reviews.Request(KnOwl.Contracts.Artifacts.ContractArtifactType.Event, versionId, operation,
                User.Identity?.Name ?? "Unauthenticated local user", cancellationToken);
            return RedirectToPage("/Contracts/Reviews/Details", new { id = review.Id });
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException) { StatusMessage = ex.Message; }
        return RedirectToPage(new { id, versionId });
    }
    private async Task<IActionResult?> Load(Guid id, Guid versionId, CancellationToken cancellationToken)
    {
        Event = await events.GetById(id, includeVersions: true, cancellationToken);
        if (Event is null)
        {
            return NotFound();
        }

        Version = Event.Versions.FirstOrDefault(x => x.Id == versionId);
        if (Version is null)
        {
            return NotFound();
        }

        FormattedPayloadSchemaJson = FormatJson(Version.PayloadSchemaJson);
        AllowedTargets = promotion.GetAllowedTargets(Version.Status);
        if (reviews is not null) ReviewHistory = (await reviews.Query(new(Kind: KnOwl.Contracts.Artifacts.ContractArtifactType.Event, VersionId: versionId, PageSize: 5), cancellationToken)).Items;
        return null;
    }

    public static string FormatJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return "{}";
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (JsonException)
        {
            return json;
        }
    }
}
