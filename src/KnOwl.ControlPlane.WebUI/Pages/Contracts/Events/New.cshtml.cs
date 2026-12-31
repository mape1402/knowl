using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.Events;

[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.events.read")]
public class NewModel : PageModel
{
    public IActionResult OnGet()
    {
        return RedirectToPage("/Contracts/Events/Index");
    }

    [KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.events.write")]
    public IActionResult OnPost()
    {
        return RedirectToPage("/Contracts/Events/Index");
    }
}
