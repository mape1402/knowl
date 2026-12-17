using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.Routing;
using Zoorce.Web.UI.Layout.Components;

namespace KnOwl.WebUI.Shell;

/// <summary>Resolves contextual Back destinations for the shared Zoorce navbar.</summary>
public sealed class KnOwlTopBarNavigationResolver(IUrlHelperFactory urls)
{
    /// <summary>Returns a safe local parent destination without duplicating Back in page content.</summary>
    public ZoorceTopBarBackOptions Resolve(ViewContext context)
    {
        var url = urls.GetUrlHelper(context);
        var page = context.RouteData.Values["page"]?.ToString() ?? string.Empty;
        string? Value(string key) => context.RouteData.Values[key]?.ToString() ?? context.HttpContext.Request.Query[key].FirstOrDefault();
        string? destination = null;
        if (page.StartsWith("/Contracts/", StringComparison.OrdinalIgnoreCase))
        {
            var parts = page.Split('/');
            if (parts.Length >= 4)
            {
                var catalog = $"/Contracts/{parts[2]}";
                destination = parts[3] switch
                {
                    "Version" => url.Page(catalog + "/View", new { id = Value("id") }),
                    "View" or "Details" or "Create" or "New" or "NewVersion" or "Edit" => url.Page(catalog + "/Index"),
                    "Index" when !string.IsNullOrEmpty(Value("groupKey")) => url.Page(catalog + "/Index"),
                    _ => null
                };
            }
        }
        else if (page.StartsWith("/Documentation/", StringComparison.OrdinalIgnoreCase))
        {
            destination = page.Split('/').Last() switch
            {
                "Space" => url.Page("/Documentation/Index"),
                "Topic" => url.Page("/Documentation/Space", new { spaceId = Value("spaceId") }),
                "Page" => url.Page("/Documentation/Topic", new { spaceId = Value("spaceId"), topicId = Value("topicId") }),
                "PageVersion" or "View" => url.Page("/Documentation/Page", new { spaceId = Value("spaceId"), topicId = Value("topicId"), pageId = Value("pageId") }),
                _ => null
            };
        }
        else if (page.Equals("/Artifacts/View", StringComparison.OrdinalIgnoreCase)) destination = url.Page("/Artifacts/Index");
        var requested = context.HttpContext.Request.Query["returnUrl"].ToString();
        var pathBase = context.HttpContext.Request.PathBase.Value ?? string.Empty;
        if (destination is not null && url.IsLocalUrl(requested) &&
            (pathBase.Length == 0 || requested.StartsWith(pathBase + "/", StringComparison.OrdinalIgnoreCase))) destination = requested;
        return new() { Visible = !string.IsNullOrEmpty(destination), Label = "Back", Url = destination };
    }
}
