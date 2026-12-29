using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Registry;
using KnOwl.ControlPlane.Storage.EntityFramework.Design.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Data;

namespace KnOwl.ControlPlane.Storage.EntityFramework.Registry;

internal sealed class VersionLineageRegistryRepository(KnOwlDbContext db, IBoundedContextRegistry owners) : IVersionLineageRegistryRepository
{
    public async Task Deprecate(InventoryVersionId version, InventoryVersionId? replacement, CancellationToken cancellationToken = default)
    {
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
            : null;
        var original = await Resolve(version, cancellationToken);
        if (replacement is not null)
        {
            var next = await Resolve(replacement, cancellationToken);
            if (original.Kind != next.Kind) throw new ArgumentException("Replacement kind must match the original.");
            var existing = await GetLineage(replacement, cancellationToken);
            if (next.Id == original.Id || existing.Deprecations.Any(x =>
                (x.Version.Id == original.Id && x.Version.Kind == original.Kind) ||
                (x.Replacement?.Id == original.Id && x.Replacement.Kind == original.Kind)))
                throw new InvalidOperationException("Replacement lineage would contain a cycle.");
        }
        if (await db.Set<InventoryDeprecation>().AnyAsync(x => x.Kind == original.Kind && x.VersionId == original.Id, cancellationToken))
            throw new InvalidOperationException("This version is already deprecated.");
        db.Add(new InventoryDeprecation { Kind = original.Kind, VersionId = original.Id, ReplacementId = replacement?.Id });
        await Save(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
    }

    public async Task AddDependency(InventoryVersionId dependent, InventoryVersionId target, CancellationToken cancellationToken = default)
    {
        var source = await Resolve(dependent, cancellationToken);
        var destination = await Resolve(target, cancellationToken);
        if (source.Kind == destination.Kind && source.Id == destination.Id) throw new ArgumentException("A version cannot depend on itself.");
        if (await db.Set<InventoryDependency>().AnyAsync(x => x.DependentKind == source.Kind && x.DependentId == source.Id && x.TargetKind == destination.Kind && x.TargetId == destination.Id, cancellationToken))
            throw new InvalidOperationException("This dependency is already registered.");
        db.Add(new InventoryDependency { DependentKind = source.Kind, DependentId = source.Id, TargetKind = destination.Kind, TargetId = destination.Id });
        await Save(cancellationToken);
    }

    public async Task<VersionLineage> GetLineage(InventoryVersionId version, CancellationToken cancellationToken = default)
    {
        var target = await Resolve(version, cancellationToken);
        var entries = new List<VersionDeprecation>();
        var visited = new HashSet<Guid>();
        var current = target;
        while (true)
        {
            if (!visited.Add(current.Id)) throw new InvalidOperationException("Replacement lineage contains a cycle.");
            var row = await db.Set<InventoryDeprecation>().AsNoTracking().SingleOrDefaultAsync(x => x.Kind == current.Kind && x.VersionId == current.Id, cancellationToken);
            if (row is null) break;
            var next = row.ReplacementId is { } id ? await Resolve(new(current.Kind, id), cancellationToken) : null;
            entries.Add(new(current, next));
            if (next is null) break;
            current = next;
        }
        return VersionLineageCalculator.Lineage(target, entries);
    }

    public async Task<VersionImpact> GetImpact(InventoryVersionId version, CancellationToken cancellationToken = default)
    {
        var target = await Resolve(version, cancellationToken);
        var entries = new List<VersionDependency>();
        var unresolved = new HashSet<OrchestrationConsumer>();
        var visited = new HashSet<(string, Guid)>();
        var pending = new Queue<InventoryVersion>(); pending.Enqueue(target);
        while (pending.TryDequeue(out var current))
        {
            if (!visited.Add((current.Kind, current.Id))) continue;
            var rows = await db.Set<InventoryDependency>().AsNoTracking().Where(x => x.TargetKind == current.Kind && x.TargetId == current.Id).ToArrayAsync(cancellationToken);
            foreach (var row in rows)
            {
                var dependent = await Resolve(new(row.DependentKind, row.DependentId), cancellationToken);
                entries.Add(new(dependent, current)); pending.Enqueue(dependent);
            }
            if (current.Kind == "service")
            {
                var apiIds = await db.Set<ApiOperationVersion>().AsNoTracking().Where(x => x.ServiceId == current.Id).Select(x => x.Id).ToArrayAsync(cancellationToken);
                var consumerIds = await db.Set<MessagingEndpointVersion>().AsNoTracking().Where(x => x.ServiceId == current.Id && x.Role == "consumer").Select(x => x.Id).ToArrayAsync(cancellationToken);
                foreach (var id in apiIds) await AddKnown(new("api", id), current);
                foreach (var id in consumerIds) await AddKnown(new("consumer", id), current);
            }
            else if (current.Kind is "event" or "command")
            {
                var contractType = current.Kind == "event" ? ContractArtifactType.Event : ContractArtifactType.Command;
                var consumers = await db.Set<MessagingEndpointVersion>().AsNoTracking().Where(x => x.ContractType == contractType && x.ContractVersionId == current.Id && x.Role == "consumer").Select(x => x.Id).ToArrayAsync(cancellationToken);
                foreach (var id in consumers) await AddKnown(new("consumer", id), current);
                var flow = await db.Set<ContractFlowParticipant>().AsNoTracking().Where(x => x.ContractType == contractType && x.ContractVersionId == current.Id).ToArrayAsync(cancellationToken);
                foreach (var participant in flow)
                {
                    if (participant.Role == "ServiceConsumer" && participant.ServiceId is { } id) await AddKnown(new("service", id), current);
                    if (participant.Role == "OrchestrationConsumer") unresolved.Add(new(participant.OrchestrationKey!, participant.OrchestrationVersion!));
                }
                var operations = await db.Set<ApiOperationVersion>().AsNoTracking().Where(x => x.RequestContractJson != null || x.ResponseContractJson != null).ToArrayAsync(cancellationToken);
                foreach (var operation in operations)
                    if (Matches(operation.RequestContractJson, current) || Matches(operation.ResponseContractJson, current)) await AddKnown(new("api", operation.Id), current);
            }
        }
        var result = VersionLineageCalculator.Impact(target, entries);
        return result with { UnresolvedOrchestrations = unresolved.OrderBy(x => x.Key, StringComparer.Ordinal).ThenBy(x => x.VersionNumber, StringComparer.Ordinal).ToArray() };

        async Task AddKnown(InventoryVersionId id, InventoryVersion source)
        {
            var dependent = await Resolve(id, cancellationToken);
            entries.Add(new(dependent, source)); pending.Enqueue(dependent);
        }
    }

    private static bool Matches(string? json, InventoryVersion contract)
    {
        if (json is null) return false;
        var reference = JsonSerializer.Deserialize<ApiOperationContract>(json)
            ?? throw new InvalidOperationException("An operation contains an invalid contract reference.");
        return string.Equals(reference.Type, contract.Kind, StringComparison.OrdinalIgnoreCase) &&
            reference.Key == contract.Key && reference.VersionNumber == contract.VersionNumber;
    }

    private async Task<InventoryVersion> Resolve(InventoryVersionId reference, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if (reference.Id == Guid.Empty) throw new ArgumentException("A version ID is required.");
        switch (reference.Kind)
        {
            case "service":
                var service = await db.Set<ServiceVersion>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == reference.Id, cancellationToken)
                    ?? throw new InvalidOperationException("The service version does not exist.");
                return new(reference.Kind, service.Id, service.Key, service.VersionNumber, service.OwnerTeam);
            case "api":
                var api = await db.Set<ApiOperationVersion>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == reference.Id, cancellationToken)
                    ?? throw new InvalidOperationException("The API version does not exist.");
                var apiOwner = await Resolve(new("service", api.ServiceId), cancellationToken);
                return new(reference.Kind, api.Id, api.Key, api.VersionNumber, apiOwner.OwnerTeam);
            case "consumer":
                var consumer = await db.Set<MessagingEndpointVersion>().AsNoTracking().SingleOrDefaultAsync(x => x.Id == reference.Id && x.Role == "consumer", cancellationToken)
                    ?? throw new InvalidOperationException("The consumer version does not exist.");
                var consumerOwner = await Resolve(new("service", consumer.ServiceId), cancellationToken);
                return new(reference.Kind, consumer.Id, consumer.Key, consumer.VersionNumber, consumerOwner.OwnerTeam);
            case "event":
                var eventVersion = await db.EventVersions.AsNoTracking().Include(x => x.EventDefinition).SingleOrDefaultAsync(x => x.Id == reference.Id, cancellationToken)
                    ?? throw new InvalidOperationException("The event version does not exist.");
                return await Contract(reference, ContractArtifactType.Event, eventVersion.EventDefinition.Key, eventVersion.VersionNumber, cancellationToken);
            case "command":
                var command = await db.CommandVersions.AsNoTracking().Include(x => x.CommandDefinition).SingleOrDefaultAsync(x => x.Id == reference.Id, cancellationToken)
                    ?? throw new InvalidOperationException("The command version does not exist.");
                return await Contract(reference, ContractArtifactType.Command, command.CommandDefinition.Key, command.VersionNumber, cancellationToken);
            default: throw new ArgumentException("Specify service, api, consumer, event or command.");
        }
    }

    private async Task<InventoryVersion> Contract(InventoryVersionId reference, ContractArtifactType type, string key, string version, CancellationToken cancellationToken)
    {
        var owner = await owners.GetContractOwner(type, key, version, cancellationToken)
            ?? throw new InvalidOperationException("The contract version has no explicit owner.");
        return new(reference.Kind, reference.Id, key, version, owner.OwnerTeam);
    }

    private async Task Save(CancellationToken cancellationToken)
    {
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (BoundedContextRegistryRepository.IsUniqueViolation(error))
        { throw new InvalidOperationException("This lineage relationship is already registered.", error); }
    }
}
