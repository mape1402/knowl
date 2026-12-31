using KnOwl.WebUI.Shell;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Registry;

/// <summary>Authorizes the registry workspace while each registration API enforces its write permission.</summary>
[KnOwlPagePermission("knowl.registry.read")]
public sealed class IndexModel : PageModel { }
