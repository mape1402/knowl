using Microsoft.AspNetCore.Builder;

namespace KnOwl.ControlPlane.WebUI;

/// <summary>Renders browser failures in the host shell while preserving API and asset error responses.</summary>
public static class KnOwlBrowserStatusPagesExtensions
{
    /// <summary>Re-executes unhandled browser status responses through the shared status page.</summary>
    public static IApplicationBuilder UseKnOwlBrowserStatusPages(this IApplicationBuilder app) => app.UseWhen(
        context => !context.Request.Path.StartsWithSegments("/api") &&
            !context.Request.Path.StartsWithSegments("/_content") &&
            !context.Request.Path.StartsWithSegments("/health") &&
            !context.Request.Path.StartsWithSegments("/Status"),
        browser => browser.UseStatusCodePagesWithReExecute("/Status/{0}"));
}
