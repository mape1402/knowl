using KnOwl.Auditing.Storage;
using KnOwl.ControlPlane.Storage.EntityFramework.Auditing;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using KnOwl.ControlPlane.Design.Storage;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.ControlPlane.Storage.EntityFramework;

/// <summary>
/// Registers EF Core storage dependencies for KnOwl async contract features.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the KnOwl DbContext and repository implementations using the provided DbContext configuration.
    /// </summary>
    public static IServiceCollection AddKnOwlControlPlaneStorageEntityFramework(
        this IServiceCollection services,
        Action<DbContextOptionsBuilder> configureDbContext)
    {
        ArgumentNullException.ThrowIfNull(configureDbContext);

        services.AddKnOwlAuditPartition<KnOwlControlPlaneAuditPartition>();
        services.AddDbContext<KnOwlDbContext>(configureDbContext);
        services.AddScoped<IBoundedContextRegistryRepository, BoundedContextRegistryRepository>();
        services.AddScoped<IBoundedContextRegistry>(provider => provider.GetRequiredService<IBoundedContextRegistryRepository>());
        services.AddScoped<IContractFlowRegistryRepository>(provider => (IContractFlowRegistryRepository)provider.GetRequiredService<IBoundedContextRegistryRepository>());
        services.AddScoped<IContractFlowRegistry>(provider => provider.GetRequiredService<IContractFlowRegistryRepository>());
        services.AddScoped<IApiOperationRegistryRepository, ApiOperationRegistryRepository>();
        services.AddScoped<IApiOperationRegistry>(provider => provider.GetRequiredService<IApiOperationRegistryRepository>());
        services.AddScoped<IMessagingInventoryRegistryRepository>(provider => (IMessagingInventoryRegistryRepository)provider.GetRequiredService<IBoundedContextRegistryRepository>());
        services.AddScoped<IMessagingInventoryRegistry>(provider => provider.GetRequiredService<IMessagingInventoryRegistryRepository>());
        services.AddScoped<IVersionLineageRegistryRepository, VersionLineageRegistryRepository>();
        services.AddScoped<IVersionLineageRegistry>(provider => provider.GetRequiredService<IVersionLineageRegistryRepository>());
        services.AddScoped<IBackendMapGraph, BackendMapGraphRepository>();
        services.AddScoped<IBackendMapDocumentationRegistry, BackendMapDocumentationRegistry>();
        services.AddScoped<IBackendMapOrchestrationRegistry, BackendMapOrchestrationRegistry>();
        services.AddScoped<ICapabilityRegistryRepository, CapabilityRegistryRepository>();
        services.AddScoped<ICapabilityRegistry>(provider => provider.GetRequiredService<ICapabilityRegistryRepository>());
        services.AddScoped<IEventRepository, EventRepository>();
        services.AddScoped<IContractReviewRepository, ContractReviewRepository>();
        services.AddScoped<ICommandRepository, CommandRepository>();
        services.AddScoped<ISchemaTypeRepository, SchemaTypeRepository>();
        services.AddScoped<IContractFieldMetadataRepository, ContractFieldMetadataRepository>();
        services.AddScoped<ILanguageTypeMappingRepository, LanguageTypeMappingRepository>();
        services.AddScoped<ILanguageTypeBundleRepository, LanguageTypeBundleRepository>();
        return services;
    }
}
