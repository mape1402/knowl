using KnOwl.Contracts.Authorization;
using KnOwl.Contracts.Auditing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KnOwl.WolfAuth;

/// <summary>Opts a host into reusable WolfAuth-backed KnOwl authorization without changing authentication configuration.</summary>
public static class KnOwlAuthorizationServiceCollectionExtensions
{
    /// <summary>Adds the Local/Remote-independent adapter after the host configures WolfAuth and KnOwl catalog metadata.</summary>
    public static IServiceCollection AddKnOwlWolfAuthAuthorization(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.Replace(ServiceDescriptor.Scoped<IKnOwlAuthorizer, KnOwlWolfAuthAuthorizer>());
        services.TryAddScoped<KnOwlAuditContext>();
        services.TryAddScoped<KnOwlWolfAuthAuditSource>();
        services.TryAddScoped<IKnOwlIdentityAuditSource>(provider => provider.GetRequiredService<KnOwlWolfAuthAuditSource>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IKnOwlOperationAuditPartition, KnOwlWolfAuthAuditSource>());
        return services;
    }
}
