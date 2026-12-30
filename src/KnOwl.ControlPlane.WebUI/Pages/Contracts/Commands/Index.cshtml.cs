using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using KnOwl.Contracts.Authorization;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Commands;

[KnOwl.WebUI.Shell.KnOwlPageResource(KnOwl.Contracts.Authorization.KnOwlResourceKind.CommandDefinition, AllowUnboundRead = true)]
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.commands.read")]
public class IndexModel(ICommandInteractionService commands, KnOwlResourceVisibility visibility) : PageModel
{
    public IReadOnlyList<CommandDefinition> Commands { get; private set; } = [];
    public int TotalCommands { get; private set; }

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var commandRows = await visibility.FilterAsync(await commands.GetAll(cancellationToken), KnOwlResourceKind.CommandDefinition,
            "knowl.commands.read", item => item.Id, cancellationToken);
        TotalCommands = commandRows.Count;
        Search = Normalize(Search);
        Commands = string.IsNullOrWhiteSpace(Search)
            ? commandRows
            : commandRows.Where(MatchesSearch).ToArray();
    }

    [KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.commands.write")]
    public async Task<IActionResult> OnPostDeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await commands.Delete(id, cancellationToken);
        return RedirectToPage();
    }

    private bool MatchesSearch(CommandDefinition item)
        => Contains(item.Name)
            || Contains(item.Key)
            || Contains(item.Description)
            || Contains(item.IsActive ? "Active" : "Inactive")
            || item.Versions.Any(version =>
                Contains(version.VersionNumber)
                || Contains(version.Comment)
                || Contains(version.Status.ToString()));

    private bool Contains(string? value)
        => !string.IsNullOrWhiteSpace(Search)
            && !string.IsNullOrWhiteSpace(value)
            && value.Contains(Search, StringComparison.OrdinalIgnoreCase);

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
