using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.TestHosting;

/// <summary>Configures environment guards and the exact shared QA connector for sample test hosts.</summary>
public static class KnOwlTestHostingExtensions
{
    public static void AddKnOwlTestHosting(this WebApplicationBuilder builder, string connectionName, bool mongo = false)
    {
        new KnOwlTestEnvironment(builder.Configuration).Validate(connectionName, mongo);
        builder.Services.AddSingleton<KnOwlTestHostIdentity>();
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            if (builder.Configuration["PublicIngress:KnownProxy"] is { Length: > 0 } address)
            {
#if NET10_0_OR_GREATER
                options.KnownIPNetworks.Clear();
#else
                options.KnownNetworks.Clear();
#endif
                options.KnownProxies.Clear();
                options.KnownProxies.Add(IPAddress.Parse(address));
            }
        });
    }

    public static void UseKnOwlTestHosting(this WebApplication app)
    {
        app.UseForwardedHeaders();
        app.MapGet("/test-host/identity", (KnOwlTestHostIdentity identity) => Results.Ok(identity));
    }
}
