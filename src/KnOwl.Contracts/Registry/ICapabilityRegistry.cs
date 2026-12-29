namespace KnOwl.Contracts.Registry;

/// <summary>Reads an exact capability version and all of its declared providers.</summary>
public interface ICapabilityRegistry
{
    Task<CapabilityRegistration?> GetCapability(string key, string versionNumber, CancellationToken cancellationToken = default);
}

/// <summary>An explicitly owned capability version and every registered provider.</summary>
public sealed record CapabilityRegistration(Guid Id, string Key, string VersionNumber, string OwnerTeam, string Maturity, IReadOnlyList<ServiceRegistration> Providers)
{
    /// <summary>No provider is inferred for an orphaned capability.</summary>
    public bool IsOrphan => Providers.Count == 0;
    /// <summary>Multiple providers are returned rather than selecting one implicitly.</summary>
    public bool HasMultipleProviders => Providers.Count > 1;
}
