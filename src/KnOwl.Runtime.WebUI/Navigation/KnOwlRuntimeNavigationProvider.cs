using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Zoorce.Web.UI.Abstractions.Navigation;

namespace KnOwl.Runtime.WebUI.Navigation;

/// <summary>Supplies the existing Runtime destinations to the shared navigation component.</summary>
public sealed class KnOwlRuntimeNavigationProvider : INavigationProvider
{
    private readonly IOptions<KnOwlRuntimeHomeOptions> _home;
    private readonly IHttpContextAccessor _context;

    /// <summary>Initializes the provider with host home and request configuration.</summary>
    public KnOwlRuntimeNavigationProvider(IOptions<KnOwlRuntimeHomeOptions> home, IHttpContextAccessor context)
    {
        _home = home;
        _context = context;
    }

    /// <summary>Returns Runtime home, artifacts and connection-management navigation.</summary>
    public IReadOnlyList<NavigationItem> GetItems()
    {
        var home = string.IsNullOrWhiteSpace(_home.Value.Path) || !_home.Value.Path.StartsWith('/') ? "/" : _home.Value.Path;
        return [Item("Home", home, NavigationMatchMode.Exact), Item("Artifacts", "/Artifacts"), Item("Control Planes", "/ControlPlanes")];
    }

    private NavigationItem Item(string text, string path, NavigationMatchMode mode = NavigationMatchMode.Prefix)
    {
        var url = (_context.HttpContext?.Request.PathBase.Value ?? string.Empty) + path;
        return new NavigationItem(text, url, "•", MatchMode: mode, ActiveUrls: [path, url]);
    }
}
