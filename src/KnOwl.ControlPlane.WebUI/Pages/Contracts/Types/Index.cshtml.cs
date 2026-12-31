using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using KnOwl.Contracts.Authorization;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Types;

[KnOwl.WebUI.Shell.KnOwlPageResource(KnOwl.Contracts.Authorization.KnOwlResourceKind.SchemaType, AllowUnboundRead = true)]
[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.schema-types.read")]
public class IndexModel(ISchemaTypeInteractionService schemaTypes, KnOwlResourceVisibility visibility) : PageModel
{
    public IReadOnlyList<SchemaTypeDefinition> Types { get; private set; } = [];
    public int TotalTypes { get; private set; }

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var typeRows = await visibility.FilterAsync(await schemaTypes.GetAll(cancellationToken), KnOwlResourceKind.SchemaType,
            "knowl.schema-types.read", item => item.Id, cancellationToken);
        TotalTypes = typeRows.Count;
        Search = Normalize(Search);
        Types = (string.IsNullOrWhiteSpace(Search)
                ? typeRows
                : typeRows.Where(MatchesSearch))
            .OrderBy(x => x.IsSystem)
            .ThenBy(x => x.Name)
            .ToList();
    }

    [KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.schema-types.write")]
    public async Task<IActionResult> OnPostDeactivateAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await schemaTypes.GetById(id, cancellationToken: cancellationToken);
        if (entity is not null)
        {
            await schemaTypes.UpdateDefinition(
                entity.Id,
                entity.Key,
                entity.Name,
                entity.Description,
                isActive: false,
                DateTime.UtcNow,
                cancellationToken);
        }

        return RedirectToPage();
    }

    private bool MatchesSearch(SchemaTypeDefinition item)
        => Contains(item.Name)
            || Contains(item.Key)
            || Contains(item.Description)
            || Contains(item.IsSystem ? "System" : "Custom")
            || Contains(item.IsActive ? "Active" : "Inactive")
            || item.Versions.Any(version =>
                Contains(version.VersionNumber)
                || Contains(version.Comment)
                || Contains(version.DefinitionJson)
                || Contains(version.IsActive ? "Active" : "Inactive"));

    private bool Contains(string? value)
        => !string.IsNullOrWhiteSpace(Search)
            && !string.IsNullOrWhiteSpace(value)
            && value.Contains(Search, StringComparison.OrdinalIgnoreCase);

    private static string? Normalize(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
