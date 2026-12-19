using Microsoft.AspNetCore.Http;
using Zoorce.Web.UI.Abstractions.Navigation;

namespace KnOwl.ControlPlane.WebUI.Navigation;

/// <summary>Adapts the existing KnOwl menu tree to the shared Zoorce sidebar.</summary>
public sealed class KnOwlControlPlaneNavigationProvider : INavigationProvider
{
    private readonly IMenuService _menu;
    private readonly IHttpContextAccessor _context;

    /// <summary>Initializes the provider with explicit menu and request dependencies.</summary>
    public KnOwlControlPlaneNavigationProvider(IMenuService menu, IHttpContextAccessor context)
    {
        _menu = menu;
        _context = context;
    }

    /// <summary>Preserves host menu labels, groups and destinations, including a request path base.</summary>
    public IReadOnlyList<NavigationItem> GetItems() => _menu.Items.Select(Map).ToArray();

    private NavigationItem Map(MenuItem item)
    {
        var pathBase = _context.HttpContext?.Request.PathBase.Value ?? string.Empty;
        var url = item.Url?.StartsWith('/') == true ? pathBase + item.Url : item.Url;
        return new NavigationItem(item.Text, url, item.HasChildren ? "◈" : "•",
            item.Children.Select(Map).ToArray(),
            MatchMode: string.Equals(item.Url, "/apis", StringComparison.OrdinalIgnoreCase) ? NavigationMatchMode.Exact : NavigationMatchMode.Auto,
            ActiveUrls: item.Url is null ? null : [item.Url, url!]);
    }
}
