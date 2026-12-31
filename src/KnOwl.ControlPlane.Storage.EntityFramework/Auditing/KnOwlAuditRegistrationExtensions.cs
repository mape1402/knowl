using KnOwl.Contracts.Auditing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KnOwl.Auditing.Storage;

/// <summary>Shares the host scope and aggregates explicitly configured persistent audit partitions.</summary>
internal static class KnOwlAuditRegistrationExtensions
{
    /// <summary>Registers audit services without installing a transient production store or replacing host authorization.</summary>
    internal static IServiceCollection AddKnOwlAuditPartition<TPartition>(this IServiceCollection services)
        where TPartition : class, IKnOwlOperationAuditPartition
    {
        services.TryAddScoped<KnOwlAuditContext>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IKnOwlOperationAuditPartition, TPartition>());
        services.TryAddScoped<IKnOwlOperationAuditStore, KnOwlCompositeOperationAuditStore>();
        services.TryAddScoped<KnOwlOperationAuditWriter>();
        services.TryAddScoped<KnOwlAuditBoundary>();
        services.TryAddScoped<KnOwlAuditQueryService>();
        return services;
    }
}
