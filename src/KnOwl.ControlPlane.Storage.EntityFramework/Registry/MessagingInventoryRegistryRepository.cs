using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal sealed partial class BoundedContextRegistryRepository
{
    public async Task<MessagingRegistration> RegisterMessaging(MessagingRegistration registration, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(registration);
        if (registration.ServiceId == Guid.Empty) throw new ArgumentException("Specify an owning service version.");
        RequireText(registration.Key, 100, nameof(registration.Key));
        RequireText(registration.VersionNumber, 64, nameof(registration.VersionNumber));
        RequireText(registration.ChannelName, 300, nameof(registration.ChannelName));
        RequireText(registration.DeliverySemantics, 100, nameof(registration.DeliverySemantics));
        if (registration.Role is not ("producer" or "consumer")) throw new ArgumentException("Role must be producer or consumer.");
        if (registration.ChannelKind is not ("topic" or "queue")) throw new ArgumentException("Channel kind must be topic or queue.");
        var contractVersionId = await FindContractVersion(registration.ContractType, registration.ContractKey, registration.ContractVersion, cancellationToken)
            ?? throw new InvalidOperationException("The exact contract version does not exist.");
        if (!await db.Set<ServiceVersion>().AnyAsync(x => x.Id == registration.ServiceId, cancellationToken))
            throw new InvalidOperationException("The owning service version does not exist.");
        if (await db.Set<MessagingEndpointVersion>().AnyAsync(x => x.ServiceId == registration.ServiceId && x.Key == registration.Key && x.VersionNumber == registration.VersionNumber, cancellationToken))
            throw new InvalidOperationException("This messaging version is already registered for the service.");
        var entity = new MessagingEndpointVersion
        {
            ServiceId = registration.ServiceId, Key = registration.Key, VersionNumber = registration.VersionNumber,
            Role = registration.Role, ChannelKind = registration.ChannelKind, ChannelName = registration.ChannelName,
            ContractType = registration.ContractType, ContractVersionId = contractVersionId,
            EventVersionId = registration.ContractType == ContractArtifactType.Event ? contractVersionId : null,
            CommandVersionId = registration.ContractType == ContractArtifactType.Command ? contractVersionId : null,
            ContractKey = registration.ContractKey, ContractVersion = registration.ContractVersion,
            DeliverySemantics = registration.DeliverySemantics
        };
        db.Add(entity);
        await SaveRegistration(cancellationToken);
        return ToMessagingRegistration(entity);
    }

    public async Task<MessagingRegistration?> GetMessaging(Guid serviceId, string key, string versionNumber, CancellationToken cancellationToken = default)
    {
        if (serviceId == Guid.Empty) throw new ArgumentException("Specify an owning service version.");
        RequireText(key, 100, nameof(key)); RequireText(versionNumber, 64, nameof(versionNumber));
        var entity = await db.Set<MessagingEndpointVersion>().AsNoTracking().SingleOrDefaultAsync(x => x.ServiceId == serviceId && x.Key == key && x.VersionNumber == versionNumber, cancellationToken);
        return entity is not null && entity.Key == key && entity.VersionNumber == versionNumber ? ToMessagingRegistration(entity) : null;
    }

    public async Task<IReadOnlyList<MessagingRegistration>?> ListMessaging(Guid serviceId, CancellationToken cancellationToken = default)
    {
        if (serviceId == Guid.Empty) throw new ArgumentException("Specify an owning service version.");
        if (!await db.Set<ServiceVersion>().AsNoTracking().AnyAsync(x => x.Id == serviceId, cancellationToken)) return null;
        var entities = await db.Set<MessagingEndpointVersion>().AsNoTracking().Where(x => x.ServiceId == serviceId)
            .OrderBy(x => x.Key).ThenBy(x => x.VersionNumber).ToListAsync(cancellationToken);
        return entities.Select(ToMessagingRegistration).ToArray();
    }

    private static MessagingRegistration ToMessagingRegistration(MessagingEndpointVersion entity)
        => new(entity.Id, entity.ServiceId, entity.Key, entity.VersionNumber, entity.Role, entity.ChannelKind,
            entity.ChannelName, entity.ContractType, entity.ContractKey, entity.ContractVersion, entity.DeliverySemantics);
}
