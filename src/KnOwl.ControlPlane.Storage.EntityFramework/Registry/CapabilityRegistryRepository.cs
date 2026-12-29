using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal sealed class CapabilityRegistryRepository(KnOwlDbContext db) : ICapabilityRegistryRepository
{
    public async Task<CapabilityRegistration> RegisterCapability(string key, string versionNumber, string ownerTeam, string maturity, CancellationToken cancellationToken = default)
    {
        RequireText(key, 100, nameof(key));
        RequireText(versionNumber, 64, nameof(versionNumber));
        RequireText(ownerTeam, 100, nameof(ownerTeam));
        RequireText(maturity, 64, nameof(maturity));
        if (await db.Set<CapabilityVersion>().AnyAsync(x => x.Key == key && x.VersionNumber == versionNumber, cancellationToken))
            throw new InvalidOperationException("This capability version is already registered.");
        var capability = new CapabilityVersion { Key = key, VersionNumber = versionNumber, OwnerTeam = ownerTeam, Maturity = maturity };
        db.Add(capability);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (BoundedContextRegistryRepository.IsUniqueViolation(error))
        { throw new InvalidOperationException("This capability version is already registered.", error); }
        return new(capability.Id, capability.Key, capability.VersionNumber, capability.OwnerTeam, capability.Maturity, []);
    }

    public async Task AddProvider(Guid capabilityId, Guid serviceId, CancellationToken cancellationToken = default)
    {
        if (capabilityId == Guid.Empty || serviceId == Guid.Empty) throw new ArgumentException("Capability and service IDs are required.");
        if (!await db.Set<CapabilityVersion>().AnyAsync(x => x.Id == capabilityId, cancellationToken) ||
            !await db.Set<ServiceVersion>().AnyAsync(x => x.Id == serviceId, cancellationToken))
            throw new InvalidOperationException("The capability and provider service must both exist.");
        if (await db.Set<CapabilityProvider>().AnyAsync(x => x.CapabilityId == capabilityId && x.ServiceId == serviceId, cancellationToken))
            throw new InvalidOperationException("This service is already registered as a provider.");
        db.Add(new CapabilityProvider { CapabilityId = capabilityId, ServiceId = serviceId });
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (BoundedContextRegistryRepository.IsUniqueViolation(error))
        { throw new InvalidOperationException("This service is already registered as a provider.", error); }
    }

    public async Task<CapabilityRegistration?> GetCapability(string key, string versionNumber, CancellationToken cancellationToken = default)
    {
        RequireText(key, 100, nameof(key));
        RequireText(versionNumber, 64, nameof(versionNumber));
        var capability = await db.Set<CapabilityVersion>().AsNoTracking().SingleOrDefaultAsync(x => x.Key == key && x.VersionNumber == versionNumber, cancellationToken);
        if (capability is null || capability.Key != key || capability.VersionNumber != versionNumber) return null;
        var providerIds = await db.Set<CapabilityProvider>().AsNoTracking().Where(x => x.CapabilityId == capability.Id).Select(x => x.ServiceId).ToListAsync(cancellationToken);
        var services = await db.Set<ServiceVersion>().AsNoTracking().Where(x => providerIds.Contains(x.Id)).OrderBy(x => x.Key).ThenBy(x => x.VersionNumber).ThenBy(x => x.Id).ToListAsync(cancellationToken);
        if (services.Count != providerIds.Count) throw new InvalidOperationException("A registered provider service is missing.");
        var providers = new List<ServiceRegistration>();
        foreach (var service in services)
        {
            var environments = await db.Set<ServiceEnvironment>().AsNoTracking().Where(x => x.ServiceId == service.Id).Select(x => x.EnvironmentId).ToListAsync(cancellationToken);
            providers.Add(new(service.Id, service.BoundedContextId, service.Key, service.VersionNumber, service.OwnerTeam, service.Lifecycle, environments.Order().ToArray()));
        }
        return new(capability.Id, capability.Key, capability.VersionNumber, capability.OwnerTeam, capability.Maturity, providers.AsReadOnly());
    }

    private static void RequireText(string value, int maximum, string name)
    {
        if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Length > maximum)
            throw new ArgumentException($"Specify a non-blank value of at most {maximum} characters without surrounding spaces.", name);
    }
}
