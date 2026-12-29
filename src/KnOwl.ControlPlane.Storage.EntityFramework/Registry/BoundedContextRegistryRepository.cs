using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal sealed partial class BoundedContextRegistryRepository(KnOwlDbContext db) : IBoundedContextRegistryRepository, IContractFlowRegistryRepository, IMessagingInventoryRegistryRepository
{
    public async Task<BoundedContextRegistration> RegisterBoundedContext(
        string key, string versionNumber, string ownerTeam, RegistryLifecycle lifecycle,
        CancellationToken cancellationToken = default)
    {
        RequireRegistration(key, versionNumber, ownerTeam, lifecycle);
        if (await db.Set<BoundedContextVersion>().AnyAsync(x => x.Key == key && x.VersionNumber == versionNumber, cancellationToken))
            throw new InvalidOperationException("This bounded context version is already registered.");

        var context = new BoundedContextVersion
        {
            Key = key, VersionNumber = versionNumber, OwnerTeam = ownerTeam, Lifecycle = lifecycle
        };
        db.Add(context);
        await SaveRegistration(cancellationToken);
        return context.ToRegistration();
    }

    public async Task<ServiceRegistration> RegisterService(
        Guid boundedContextId, string key, string versionNumber, string ownerTeam, RegistryLifecycle lifecycle,
        IReadOnlyCollection<Guid> environmentIds, CancellationToken cancellationToken = default)
    {
        RequireRegistration(key, versionNumber, ownerTeam, lifecycle);
        ArgumentNullException.ThrowIfNull(environmentIds);
        var environments = environmentIds.Order().ToArray();
        if (environments.Length == 0 || environments.Contains(Guid.Empty) || environments.Distinct().Count() != environments.Length)
            throw new ArgumentException("Specify one or more distinct runtime environment IDs.", nameof(environmentIds));

        if (!await db.Set<BoundedContextVersion>().AnyAsync(x => x.Id == boundedContextId, cancellationToken))
            throw new InvalidOperationException("The bounded context version is not registered.");

        if (await db.RuntimeEnvironments.CountAsync(x => environments.Contains(x.Id), cancellationToken) != environments.Length)
            throw new InvalidOperationException("One or more runtime environments are not registered.");

        if (await db.Set<ServiceVersion>().AnyAsync(x => x.BoundedContextId == boundedContextId &&
            x.Key == key && x.VersionNumber == versionNumber, cancellationToken))
            throw new InvalidOperationException("This service version is already registered in the bounded context.");

        var service = new ServiceVersion
        {
            BoundedContextId = boundedContextId, Key = key, VersionNumber = versionNumber,
            OwnerTeam = ownerTeam, Lifecycle = lifecycle
        };
        db.Add(service);
        db.AddRange(environments.Select(id => new ServiceEnvironment { ServiceId = service.Id, EnvironmentId = id }));
        await SaveRegistration(cancellationToken);
        return ToRegistration(service, environments);
    }

    public async Task AssignContractOwner(
        ContractArtifactType contractType, string contractKey, string versionNumber,
        Guid boundedContextId, Guid? serviceId = null, CancellationToken cancellationToken = default)
    {
        var versionId = await FindContractVersion(contractType, contractKey, versionNumber, cancellationToken)
            ?? throw new InvalidOperationException("The exact contract version does not exist.");

        if (!await db.Set<BoundedContextVersion>().AnyAsync(x => x.Id == boundedContextId, cancellationToken))
            throw new InvalidOperationException("The owning bounded context version is not registered.");

        if (serviceId.HasValue && !await db.Set<ServiceVersion>().AnyAsync(
            x => x.Id == serviceId.Value && x.BoundedContextId == boundedContextId, cancellationToken))
            throw new InvalidOperationException("The owning service version is not registered in the specified bounded context.");

        if (await FindAssignment(contractType, versionId, cancellationToken) is not null)
            throw new InvalidOperationException("This contract version already has an owner.");

        db.Add(new ContractOwnerAssignment
        {
            ContractType = contractType,
            ContractVersionId = versionId,
            EventVersionId = contractType == ContractArtifactType.Event ? versionId : null,
            CommandVersionId = contractType == ContractArtifactType.Command ? versionId : null,
            BoundedContextId = boundedContextId,
            ServiceId = serviceId
        });
        await SaveRegistration(cancellationToken);
    }

    public async Task<BoundedContextRegistration?> GetBoundedContext(
        string contextKey, string versionNumber, CancellationToken cancellationToken = default)
    {
        RequireText(contextKey, 100, nameof(contextKey));
        RequireText(versionNumber, 64, nameof(versionNumber));
        var context = await db.Set<BoundedContextVersion>().AsNoTracking().SingleOrDefaultAsync(
            x => x.Key == contextKey && x.VersionNumber == versionNumber, cancellationToken);
        return context is not null && context.Key == contextKey && context.VersionNumber == versionNumber
            ? context.ToRegistration()
            : null;
    }

    public async Task<ServiceRegistration?> GetService(
        Guid boundedContextId, string serviceKey, string versionNumber, CancellationToken cancellationToken = default)
    {
        RequireText(serviceKey, 100, nameof(serviceKey));
        RequireText(versionNumber, 64, nameof(versionNumber));
        var service = await db.Set<ServiceVersion>().AsNoTracking().SingleOrDefaultAsync(
            x => x.BoundedContextId == boundedContextId && x.Key == serviceKey && x.VersionNumber == versionNumber,
            cancellationToken);
        return service is not null && service.Key == serviceKey && service.VersionNumber == versionNumber
            ? await ReadService(service, cancellationToken)
            : null;
    }

    public async Task<ContractOwnership?> GetContractOwner(
        ContractArtifactType contractType, string contractKey, string versionNumber,
        CancellationToken cancellationToken = default)
    {
        var versionId = await FindContractVersion(contractType, contractKey, versionNumber, cancellationToken);
        if (versionId is null)
            return null;

        var assignment = await FindAssignment(contractType, versionId.Value, cancellationToken);
        if (assignment is null)
            return null;

        var context = await db.Set<BoundedContextVersion>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.Id == assignment.BoundedContextId, cancellationToken)
            ?? throw new InvalidOperationException("The contract owner refers to a missing bounded context version.");

        if (assignment.ServiceId is null)
            return new ContractOwnership(contractType, contractKey, versionNumber, context.ToRegistration(), null);

        var service = await db.Set<ServiceVersion>().AsNoTracking().SingleOrDefaultAsync(
            x => x.Id == assignment.ServiceId && x.BoundedContextId == context.Id, cancellationToken)
            ?? throw new InvalidOperationException("The contract owner refers to a missing service version in its bounded context.");

        return new ContractOwnership(contractType, contractKey, versionNumber,
            context.ToRegistration(), await ReadService(service, cancellationToken));
    }

    private async Task<Guid?> FindContractVersion(
        ContractArtifactType contractType, string contractKey, string versionNumber, CancellationToken cancellationToken)
    {
        RequireText(contractKey, 100, nameof(contractKey));
        RequireText(versionNumber, 13, nameof(versionNumber));

        List<Guid> matches;
        switch (contractType)
        {
            case ContractArtifactType.Event:
                var eventDefinitions = await db.Events.AsNoTracking()
                    .Where(x => x.Key == contractKey).Select(x => new { x.Key, x.Id }).ToListAsync(cancellationToken);
                var eventIds = eventDefinitions.Where(x => x.Key == contractKey).Select(x => x.Id).ToArray();
                var events = await db.EventVersions.AsNoTracking()
                    .Where(x => eventIds.Contains(x.EventDefinitionId) && x.VersionNumber == versionNumber)
                    .Select(x => new { x.VersionNumber, x.Id }).ToListAsync(cancellationToken);
                matches = events.Where(x => x.VersionNumber == versionNumber).Select(x => x.Id).ToList();
                break;
            case ContractArtifactType.Command:
                var commandDefinitions = await db.Commands.AsNoTracking()
                    .Where(x => x.Key == contractKey).Select(x => new { x.Key, x.Id }).ToListAsync(cancellationToken);
                var commandIds = commandDefinitions.Where(x => x.Key == contractKey).Select(x => x.Id).ToArray();
                var commands = await db.CommandVersions.AsNoTracking()
                    .Where(x => commandIds.Contains(x.CommandDefinitionId) && x.VersionNumber == versionNumber)
                    .Select(x => new { x.VersionNumber, x.Id }).ToListAsync(cancellationToken);
                matches = commands.Where(x => x.VersionNumber == versionNumber).Select(x => x.Id).ToList();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(contractType), "Specify an event or command contract.");
        }

        if (matches.Count > 1)
            throw new InvalidOperationException("Multiple versions match this contract type, key, and version.");

        return matches.Count == 0 ? null : matches[0];
    }

    private Task<ContractOwnerAssignment?> FindAssignment(
        ContractArtifactType contractType, Guid versionId, CancellationToken cancellationToken)
        => db.Set<ContractOwnerAssignment>().AsNoTracking().SingleOrDefaultAsync(
            x => x.ContractType == contractType && x.ContractVersionId == versionId, cancellationToken);

    private async Task<ServiceRegistration> ReadService(ServiceVersion service, CancellationToken cancellationToken)
    {
        var environments = await db.Set<ServiceEnvironment>().AsNoTracking()
            .Where(x => x.ServiceId == service.Id).Select(x => x.EnvironmentId).ToListAsync(cancellationToken);

        return ToRegistration(service, environments.Order().ToArray());
    }

    private static ServiceRegistration ToRegistration(ServiceVersion service, Guid[] environments)
        => new(service.Id, service.BoundedContextId, service.Key, service.VersionNumber,
            service.OwnerTeam, service.Lifecycle, Array.AsReadOnly(environments));

    private async Task SaveRegistration(CancellationToken cancellationToken)
    {
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (IsUniqueViolation(error))
        {
            throw new InvalidOperationException("A registry identity or ownership assignment already exists.", error);
        }
    }

    internal static bool IsUniqueViolation(DbUpdateException error)
    {
        if (error.InnerException is not DbException provider) return false;
        if (provider.SqlState == "23505") return true;
        var type = provider.GetType();
        if (type.FullName == "Microsoft.Data.SqlClient.SqlException")
            return type.GetProperty("Number")?.GetValue(provider) is int sqlCode && sqlCode is 2601 or 2627;
        if (type.FullName == "Microsoft.Data.Sqlite.SqliteException")
            return type.GetProperty("SqliteExtendedErrorCode")?.GetValue(provider) is int sqliteCode && sqliteCode is 1555 or 2067;
        return false;
    }

    private static void RequireRegistration(string key, string versionNumber, string ownerTeam, RegistryLifecycle lifecycle)
    {
        RequireText(key, 100, nameof(key));
        RequireText(versionNumber, 64, nameof(versionNumber));
        RequireText(ownerTeam, 100, nameof(ownerTeam));
        if (!Enum.IsDefined(lifecycle))
            throw new ArgumentOutOfRangeException(nameof(lifecycle), "Specify a registry lifecycle.");
    }

    private static void RequireText(string value, int maxLength, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value.Length > maxLength)
            throw new ArgumentException($"Specify a non-blank value of at most {maxLength} characters without surrounding spaces.", parameterName);
    }
}
