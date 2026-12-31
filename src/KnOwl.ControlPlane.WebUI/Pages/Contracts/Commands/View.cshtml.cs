using System.Text.Json;
using KnOwl.ControlPlane.Application.Distribution.Artifacts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Commands;

[KnOwl.WebUI.Shell.KnOwlPageResource(KnOwl.Contracts.Authorization.KnOwlResourceKind.CommandDefinition)]
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.commands.read")]
public class ViewModel(
    ICommandInteractionService commands,
    IContractVersionPromotionService promotion,
    IContractArtifactBuilder artifactBuilder) : PageModel
{
    public CommandDefinition? Command { get; private set; }
    public CommandVersion? SelectedVersion { get; private set; }
    public IReadOnlyList<CommandVersion> Versions { get; private set; } = [];
    public string FormattedPayloadSchemaJson { get; private set; } = "{}";
    public string FormattedReplyPayloadSchemaJson { get; private set; } = "{}";
    public IReadOnlyCollection<ContractVersionStatus> AllowedTargets { get; private set; } = [];

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    public IReadOnlyCollection<ContractVersionStatus> GetAllowedTargets(ContractVersionStatus status)
        => promotion.GetAllowedTargets(status);

    [TempData]
    public string? StatusMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(Guid? id, string? version, CancellationToken cancellationToken)
    {
        if (id is null)
        {
            return NotFound();
        }

        Command = await commands.GetById(id.Value, includeVersions: true, cancellationToken);

        if (Command is null)
        {
            return NotFound();
        }

        SelectedVersion = string.IsNullOrWhiteSpace(version)
            ? Command.Versions.OrderByDescending(x => x.CreatedAtUtc).FirstOrDefault()
            : Command.Versions.FirstOrDefault(x => x.VersionNumber == version);
        Search = Normalize(Search);
        Versions = (string.IsNullOrWhiteSpace(Search)
                ? Command.Versions
                : Command.Versions.Where(MatchesSearch))
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToArray();

        if (SelectedVersion is not null)
        {
            FormattedPayloadSchemaJson = FormatJson(SelectedVersion.PayloadSchemaJson);
            FormattedReplyPayloadSchemaJson = FormatJson(SelectedVersion.ReplyPayloadSchemaJson);
            AllowedTargets = promotion.GetAllowedTargets(SelectedVersion.Status);
        }

        return Page();
    }

    [KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.contract-versions.promote", LifecycleTransition = true)]
    public async Task<IActionResult> OnPostTransitionAsync(Guid id, Guid versionId, ContractVersionStatus targetStatus, CancellationToken cancellationToken)
    {
        var definition = await commands.GetById(id, includeVersions: true, cancellationToken);
        if (definition is null || definition.Versions.All(version => version.Id != versionId)) return NotFound();
        try
        {
            await promotion.TransitionCommandVersion(versionId, targetStatus, cancellationToken);
            if (targetStatus == ContractVersionStatus.Deployed)
            {
                var artifact = await artifactBuilder.BuildCommandArtifact(versionId, cancellationToken);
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

        return RedirectToPage(new { id });
    }

    public static string FormatJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return "{}";
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            return JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions { WriteIndented = true });
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private bool MatchesSearch(CommandVersion version)
        => Contains(version.VersionNumber)
            || Contains(version.Comment)
            || Contains(version.Status.ToString())
            || Contains(string.IsNullOrWhiteSpace(version.ReplyPayloadSchemaJson) ? "Request only" : "Request and reply");

    private bool Contains(string? value)
        => !string.IsNullOrWhiteSpace(Search)
            && !string.IsNullOrWhiteSpace(value)
            && value.Contains(Search, StringComparison.OrdinalIgnoreCase);

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
