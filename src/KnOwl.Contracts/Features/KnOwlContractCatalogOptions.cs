namespace KnOwl.Contracts.Features;

/// <summary>
/// Controls whether a host exposes public contract artifact catalog endpoints.
/// </summary>
public sealed class KnOwlContractCatalogOptions
{
    /// <summary>
    /// Gets or sets whether public contract artifact catalog endpoints are mapped.
    /// </summary>
    /// <remarks>
    /// Defaults to <see langword="true"/> to preserve the existing host surface.
    /// Set to <see langword="false"/> to omit the catalog routes entirely.
    /// </remarks>
    public bool Enabled { get; set; } = true;
}
