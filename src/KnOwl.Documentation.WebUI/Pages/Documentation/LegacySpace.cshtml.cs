using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.Documentation.WebUI.Pages.Documentation;

[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.documentation.read")]
public sealed class LegacySpaceModel : PageModel
{
    public IActionResult OnGet(Guid id)
        => RedirectToPage("/Documentation/Space", new { spaceId = id });
}
