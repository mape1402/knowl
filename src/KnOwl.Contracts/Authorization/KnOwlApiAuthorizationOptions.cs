namespace KnOwl.Contracts.Authorization;

/// <summary>
/// Configures policy names applied to KnOwl API endpoint groups.
/// </summary>
public sealed class KnOwlApiAuthorizationOptions
{
    private readonly Dictionary<string, string> _catalogDefaults = new(StringComparer.Ordinal);

    /// <summary>Fills a missing policy and records its catalog origin without changing an explicit host value.</summary>
    public void ApplyCatalogDefault(string propertyName, string policy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(policy);
        var property = PolicyProperty(propertyName);
        if (property.GetValue(this) is not null) return;
        property.SetValue(this, policy);
        _catalogDefaults[propertyName] = policy;
    }

    /// <summary>Gets the explicit host policy; generated coarse defaults yield to authoritative granular action checks.</summary>
    public string? GetHostPolicy(string propertyName)
    {
        var value = (string?)PolicyProperty(propertyName).GetValue(this);
        return value is not null && _catalogDefaults.TryGetValue(propertyName, out var generated) && value == generated ? null : value;
    }

    private System.Reflection.PropertyInfo PolicyProperty(string name)
    {
        var property = typeof(KnOwlApiAuthorizationOptions).GetProperty(name);
        return property?.PropertyType == typeof(string) && property.CanWrite ? property :
            throw new ArgumentException("A string API policy property is required.", nameof(name));
    }

    public string? FallbackPolicy { get; set; }
    public string? PortalPolicy { get; set; }
    public string? SchemaTypesReadPolicy { get; set; }
    public string? SchemaTypesWritePolicy { get; set; }
    public string? MetadataReadPolicy { get; set; }
    public string? MetadataWritePolicy { get; set; }
    public string? EventsReadPolicy { get; set; }
    public string? EventsWritePolicy { get; set; }
    public string? CommandsReadPolicy { get; set; }
    public string? CommandsWritePolicy { get; set; }
    public string? ReviewsReadPolicy { get; set; }
    public string? ReviewsWritePolicy { get; set; }
    public string? ArtifactsReadPolicy { get; set; }
    public string? ArtifactsBuildPolicy { get; set; }
    public string? RegistryReadPolicy { get; set; }
    public string? RegistryWritePolicy { get; set; }
    public string? ReleasesReadPolicy { get; set; }
    public string? ReleasesCreatePolicy { get; set; }
    public string? ReleasesExecutePolicy { get; set; }
    public string? RuntimeNodesReadPolicy { get; set; }
    public string? RuntimeNodesManagePolicy { get; set; }
    public string? RuntimeConnectionsManagePolicy { get; set; }
    public string? RuntimeArtifactsReadPolicy { get; set; }
    public string? RuntimeArtifactsApplyPolicy { get; set; }
    public string? DocumentationReadPolicy { get; set; }
    public string? DocumentationWritePolicy { get; set; }
    public string? DocumentationPublishPolicy { get; set; }
    public string? DocumentationDownloadPolicy { get; set; }
}
