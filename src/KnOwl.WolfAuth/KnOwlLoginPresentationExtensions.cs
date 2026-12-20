using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.WolfAuth;

/// <summary>Allows optional presentation modules to adapt login without taking ownership of authentication.</summary>
public static class KnOwlLoginPresentationExtensions
{
    /// <summary>Replaces only the built-in renderer, preserving host renderers in either registration order.</summary>
    public static IServiceCollection TryAddKnOwlLoginPageRenderer<TRenderer>(this IServiceCollection services)
        where TRenderer : class, IKnOwlLoginPageRenderer
    {
        ArgumentNullException.ThrowIfNull(services);
        var renderers = services.Where(service => service.ServiceType == typeof(IKnOwlLoginPageRenderer)).ToArray();
        if (renderers.Any(service => service.ImplementationType != typeof(DefaultKnOwlLoginPageRenderer))) return services;
        foreach (var renderer in renderers) services.Remove(renderer);
        services.AddScoped<IKnOwlLoginPageRenderer, TRenderer>();
        return services;
    }

    /// <summary>Builds the configured challenge destination with the same local-return policy as the auth endpoints.</summary>
    public static string GetKnOwlChallengeUrl(this HttpContext context, KnOwlWolfAuthOptions options)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);
        return KnOwlWolfAuthUrls.BuildChallengeUrl(context, options);
    }
}
