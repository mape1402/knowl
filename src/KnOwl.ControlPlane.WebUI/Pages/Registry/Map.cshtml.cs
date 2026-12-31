using KnOwl.WebUI.Shell;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Registry;

/// <summary>Authorizes read-only registry graph navigation.</summary>
[KnOwlPagePermission("knowl.registry.read")]
public sealed class MapModel : PageModel { }
