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
        options.PortalPolicy ??= Policy("portal.read");
        options.SchemaTypesReadPolicy ??= Policy("schema-types.read");
        options.SchemaTypesWritePolicy ??= Policy("schema-types.write");
        options.MetadataReadPolicy ??= Policy("metadata.read");
        options.MetadataWritePolicy ??= Policy("metadata.write");
        options.EventsReadPolicy ??= Policy("events.read");
        options.EventsWritePolicy ??= Policy("events.write");
        options.CommandsReadPolicy ??= Policy("commands.read");
        options.CommandsWritePolicy ??= Policy("commands.write");
        options.ReviewsReadPolicy ??= Policy("reviews.read");
        options.ReviewsWritePolicy ??= Policy("reviews.write");
        options.ArtifactsReadPolicy ??= Policy("artifacts.read");
        options.ArtifactsBuildPolicy ??= Policy("artifacts.build");
        options.RegistryReadPolicy ??= Policy("registry.read");
        options.RegistryWritePolicy ??= Policy("registry.write");
        options.ReleasesReadPolicy ??= Policy("releases.read");
        options.ReleasesCreatePolicy ??= Policy("releases.create");
        options.ReleasesExecutePolicy ??= Policy("releases.execute");
        options.RuntimeNodesReadPolicy ??= Policy("runtime-nodes.read");
        options.RuntimeNodesManagePolicy ??= Policy("runtime-nodes.manage");
        options.RuntimeConnectionsManagePolicy ??= Policy("runtime-connections.manage");
        options.RuntimeArtifactsReadPolicy ??= Policy("runtime-artifacts.read");
        options.RuntimeArtifactsApplyPolicy ??= Policy("runtime-artifacts.apply");
        options.DocumentationReadPolicy ??= Policy("documentation.read");
        options.DocumentationWritePolicy ??= Policy("documentation.write");
        options.DocumentationPublishPolicy ??= Policy("documentation.publish");
        options.DocumentationDownloadPolicy ??= Policy("documentation.download");
        return options;
    }

    private string Policy(string action) => _codec.CreatePermissionPolicyName(new("knowl." + action));
}
