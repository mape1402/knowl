using Microsoft.AspNetCore.Mvc.RazorPages;

namespace KnOwl.ControlPlane.WebUI.Pages;

/// <summary>Displays unavailable browser resources without losing navigation or changing the error status.</summary>
[Microsoft.AspNetCore.Authorization.AllowAnonymous]
public sealed class StatusModel : PageModel
{
    /// <summary>Gets the HTTP failure code shown in the page.</summary>
    public int HttpStatus { get; private set; }

    /// <summary>Preserves a valid client/server failure code for the rendered response.</summary>
    public void OnGet(int code)
    {
        HttpStatus = code is >= 400 and <= 599 ? code : 404;
        Response.StatusCode = HttpStatus;
    }
}
