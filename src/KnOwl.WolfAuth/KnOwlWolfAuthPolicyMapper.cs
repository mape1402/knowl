using KnOwl.Contracts.Authorization;
using global::WolfAuth.AspNetCore;

namespace KnOwl.WolfAuth;

/// <summary>Fills missing coarse API policy options while preserving every explicitly configured host policy.</summary>
public sealed class KnOwlWolfAuthPolicyMapper
{
    private readonly IWolfAuthPolicyNameCodec _codec;

    /// <summary>Initializes the policy codec supplied by the host's WolfAuth integration.</summary>
    public KnOwlWolfAuthPolicyMapper(IWolfAuthPolicyNameCodec codec) => _codec = codec;

    /// <summary>Maps only null options; configured fallback, custom policies and explicit empty values remain unchanged.</summary>
    public KnOwlApiAuthorizationOptions ApplyDefaults(KnOwlApiAuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.ApplyCatalogDefault(nameof(options.PortalPolicy), Policy("portal.read"));
        options.ApplyCatalogDefault(nameof(options.SchemaTypesReadPolicy), Policy("schema-types.read"));
        options.ApplyCatalogDefault(nameof(options.SchemaTypesWritePolicy), Policy("schema-types.write"));
        options.ApplyCatalogDefault(nameof(options.MetadataReadPolicy), Policy("metadata.read"));
        options.ApplyCatalogDefault(nameof(options.MetadataWritePolicy), Policy("metadata.write"));
        options.ApplyCatalogDefault(nameof(options.EventsReadPolicy), Policy("events.read"));
        options.ApplyCatalogDefault(nameof(options.EventsWritePolicy), Policy("events.write"));
        options.ApplyCatalogDefault(nameof(options.CommandsReadPolicy), Policy("commands.read"));
        options.ApplyCatalogDefault(nameof(options.CommandsWritePolicy), Policy("commands.write"));
        options.ApplyCatalogDefault(nameof(options.ReviewsReadPolicy), Policy("reviews.read"));
        options.ApplyCatalogDefault(nameof(options.ReviewsWritePolicy), Policy("reviews.write"));
        options.ApplyCatalogDefault(nameof(options.ArtifactsReadPolicy), Policy("artifacts.read"));
        options.ApplyCatalogDefault(nameof(options.ArtifactsBuildPolicy), Policy("artifacts.build"));
        options.ApplyCatalogDefault(nameof(options.RegistryReadPolicy), Policy("registry.read"));
        options.ApplyCatalogDefault(nameof(options.RegistryWritePolicy), Policy("registry.write"));
        options.ApplyCatalogDefault(nameof(options.ReleasesReadPolicy), Policy("releases.read"));
        options.ApplyCatalogDefault(nameof(options.ReleasesCreatePolicy), Policy("releases.create"));
        options.ApplyCatalogDefault(nameof(options.ReleasesExecutePolicy), Policy("releases.execute"));
        options.ApplyCatalogDefault(nameof(options.RuntimeNodesReadPolicy), Policy("runtime-nodes.read"));
        options.ApplyCatalogDefault(nameof(options.RuntimeNodesManagePolicy), Policy("runtime-nodes.manage"));
        options.ApplyCatalogDefault(nameof(options.RuntimeConnectionsManagePolicy), Policy("runtime-connections.manage"));
        options.ApplyCatalogDefault(nameof(options.RuntimeArtifactsReadPolicy), Policy("runtime-artifacts.read"));
        options.ApplyCatalogDefault(nameof(options.RuntimeArtifactsApplyPolicy), Policy("runtime-artifacts.apply"));
        options.ApplyCatalogDefault(nameof(options.DocumentationReadPolicy), Policy("documentation.read"));
        options.ApplyCatalogDefault(nameof(options.DocumentationWritePolicy), Policy("documentation.write"));
        options.ApplyCatalogDefault(nameof(options.DocumentationPublishPolicy), Policy("documentation.publish"));
        options.ApplyCatalogDefault(nameof(options.DocumentationDownloadPolicy), Policy("documentation.download"));
        return options;
    }

    private string Policy(string action) => _codec.CreatePermissionPolicyName(new("knowl." + action));
}
