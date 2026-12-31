using KnOwl.Contracts.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace KnOwl.WebUI.Shell;

/// <summary>Maps denied direct designer operations to the same generic forbidden response as KnOwl APIs.</summary>
public static class KnOwlAuthorizationErrorExtensions
{
    /// <summary>Installs bounded authorization error handling before mapping KnOwl UI and designer endpoints.</summary>
    public static IApplicationBuilder UseKnOwlAuthorizationErrors(this IApplicationBuilder app)
        => app.Use(async (context, next) =>
        {
            try { await next(context); }
            catch (KnOwlAuthorizationException) when (!context.Response.HasStarted)
            {
                context.Response.Clear();
                await Results.Problem(title: "Forbidden", statusCode: StatusCodes.Status403Forbidden,
                    extensions: new Dictionary<string, object?> { ["code"] = "forbidden" }).ExecuteAsync(context);
            }
        });
}
