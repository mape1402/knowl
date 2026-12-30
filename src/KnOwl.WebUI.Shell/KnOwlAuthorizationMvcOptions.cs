using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace KnOwl.WebUI.Shell;

/// <summary>Installs one scoped KnOwl page filter across the composed Razor modules.</summary>
public sealed class KnOwlAuthorizationMvcOptions : IConfigureOptions<MvcOptions>
{
    /// <inheritdoc />
    public void Configure(MvcOptions options)
    {
        if (!options.Filters.OfType<ServiceFilterAttribute>().Any(filter => filter.ServiceType == typeof(KnOwlPageAuthorizationFilter)))
            options.Filters.AddService<KnOwlPageAuthorizationFilter>();
    }
}
