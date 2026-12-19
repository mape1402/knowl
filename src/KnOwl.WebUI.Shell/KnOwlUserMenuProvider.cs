using System.Security.Claims;
using KnOwl.WolfAuth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Zoorce.Web.UI.Abstractions.UserContext;

namespace KnOwl.WebUI.Shell;

/// <summary>Presents guest status or existing authenticated KnOwl claims in the shared account menu.</summary>
public sealed class KnOwlUserMenuProvider : IUserMenuProvider
{
    private readonly IHttpContextAccessor _context;
    private readonly bool _enabled;
    private readonly KnOwlWolfAuthOptions _options;

    /// <summary>Initializes the adapter with explicit request and authentication-registration dependencies.</summary>
    public KnOwlUserMenuProvider(IHttpContextAccessor context, IEnumerable<IKnOwlWolfAuthRegistration> registrations,
        IOptions<KnOwlWolfAuthOptions> options)
    {
        _context = context;
        _enabled = registrations.Any();
        _options = options.Value;
    }

    /// <summary>Returns guest presentation or the authenticated profile without changing host authentication.</summary>
    public UserMenuProfile? GetCurrentUser()
    {
        var context = _context.HttpContext;
        var principal = context?.User;
        if (context is null) return null;
        if (!_enabled || principal?.Identity?.IsAuthenticated != true)
        {
            var action = _enabled
                ? new UserMenuAction("Sign in", context.Request.PathBase + _options.LoginPath)
                : new UserMenuAction("Session information", "#knowl-guest-session");
            return new UserMenuProfile("Guest", "Not signed in", Actions: [action]);
        }
        var name = principal.FindFirst("name")?.Value ?? principal.FindFirst(ClaimTypes.Name)?.Value ?? principal.Identity.Name;
        var email = principal.FindFirst("preferred_username")?.Value ?? principal.FindFirst("upn")?.Value
            ?? principal.FindFirst(ClaimTypes.Email)?.Value ?? principal.FindFirst("email")?.Value;
        if (string.IsNullOrWhiteSpace(name)) name = string.IsNullOrWhiteSpace(email) ? "Signed in" : email;
        var logout = QueryHelpers.AddQueryString(context!.Request.PathBase + _options.LogoutPath,
            _options.ReturnUrlParameter, context.Request.PathBase + "/");
        return new UserMenuProfile(name, email, Actions: [new UserMenuAction("Sign out", logout)]);
    }
}
