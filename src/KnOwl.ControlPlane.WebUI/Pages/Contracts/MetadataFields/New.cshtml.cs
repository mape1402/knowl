using KnOwl.ControlPlane.WebUI.ButterMorph;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages.Contracts.MetadataFields;

[KnOwl.WebUI.Shell.KnOwlPagePermission("knowl.metadata.read")]
public class NewModel : PageModel
{
    public string ButterMorphContext { get; private set; } = KnOwlButterMorphContext.NewMetadataField();

    public void OnGet()
    {
    }
}
