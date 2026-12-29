using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;
using Microsoft.EntityFrameworkCore;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal sealed partial class BoundedContextRegistryRepository
{
    public Task SetProducer(ContractArtifactType type, string key, string version, Guid serviceId, CancellationToken cancellationToken = default)
        => AddParticipant(type, key, version, "Producer", serviceId, null, null, cancellationToken);

    public Task AddServiceConsumer(ContractArtifactType type, string key, string version, Guid serviceId, CancellationToken cancellationToken = default)
        => AddParticipant(type, key, version, "ServiceConsumer", serviceId, null, null, cancellationToken);

    public Task AddOrchestrationConsumer(ContractArtifactType type, string key, string version, string orchestrationKey, string orchestrationVersion, CancellationToken cancellationToken = default)
    {
        RequireText(orchestrationKey, 100, nameof(orchestrationKey));
        RequireText(orchestrationVersion, 64, nameof(orchestrationVersion));
        return AddParticipant(type, key, version, "OrchestrationConsumer", null, orchestrationKey, orchestrationVersion, cancellationToken);
    }

    public async Task<ContractFlow?> GetContractFlow(ContractArtifactType type, string key, string version, CancellationToken cancellationToken = default)
    {
        var versionId = await FindContractVersion(type, key, version, cancellationToken);
        if (versionId is null) return null;
        var participants = await db.Set<ContractFlowParticipant>().AsNoTracking()
            .Where(x => x.ContractType == type && x.ContractVersionId == versionId.Value).ToListAsync(cancellationToken);
        var producers = participants.Where(x => x.Role == "Producer").ToArray();
        if (producers.Length > 1) throw new InvalidOperationException("More than one producer is registered.");
        var serviceIds = participants.Where(x => x.ServiceId.HasValue).Select(x => x.ServiceId!.Value).Distinct().ToArray();
        var services = await db.Set<ServiceVersion>().AsNoTracking().Where(x => serviceIds.Contains(x.Id)).ToListAsync(cancellationToken);
        if (services.Count != serviceIds.Length) throw new InvalidOperationException("A flow participant service is missing.");
        var registrations = new Dictionary<Guid, ServiceRegistration>();
        foreach (var service in services) registrations.Add(service.Id, await ReadService(service, cancellationToken));
        var producer = producers.Length == 0 ? null : registrations[producers[0].ServiceId!.Value];
        var consumers = participants.Where(x => x.Role == "ServiceConsumer").Select(x => registrations[x.ServiceId!.Value])
            .OrderBy(x => x.Key, StringComparer.Ordinal).ThenBy(x => x.VersionNumber, StringComparer.Ordinal).ThenBy(x => x.Id).ToArray();
        var orchestrations = participants.Where(x => x.Role == "OrchestrationConsumer")
            .Select(x => new OrchestrationConsumer(x.OrchestrationKey!, x.OrchestrationVersion!))
            .OrderBy(x => x.Key, StringComparer.Ordinal).ThenBy(x => x.VersionNumber, StringComparer.Ordinal).ToArray();
        var owner = await GetContractOwner(type, key, version, cancellationToken);
        return new(type, key, version, owner, producer, consumers, orchestrations);
    }

    private async Task AddParticipant(ContractArtifactType type, string key, string version, string role, Guid? serviceId, string? orchestrationKey, string? orchestrationVersion, CancellationToken cancellationToken)
    {
        if (serviceId == Guid.Empty) throw new ArgumentException("A service ID is required.", nameof(serviceId));
        var versionId = await FindContractVersion(type, key, version, cancellationToken)
            ?? throw new InvalidOperationException("The exact contract version does not exist.");
        if (serviceId.HasValue && !await db.Set<ServiceVersion>().AnyAsync(x => x.Id == serviceId.Value, cancellationToken))
            throw new InvalidOperationException("The specified service version is not registered.");
        if (await db.Set<ContractFlowParticipant>().AnyAsync(x => x.ContractType == type && x.ContractVersionId == versionId && x.Role == role &&
            (role == "Producer" || (x.ServiceId == serviceId && x.OrchestrationKey == orchestrationKey && x.OrchestrationVersion == orchestrationVersion)), cancellationToken))
            throw new InvalidOperationException("This participant is already registered, or a producer is already assigned.");
        db.Add(new ContractFlowParticipant
        {
            ContractType = type, ContractVersionId = versionId,
            EventVersionId = type == ContractArtifactType.Event ? versionId : null,
            CommandVersionId = type == ContractArtifactType.Command ? versionId : null,
            Role = role, ServiceId = serviceId, OrchestrationKey = orchestrationKey, OrchestrationVersion = orchestrationVersion
        });
        await SaveRegistration(cancellationToken);
    }
}
