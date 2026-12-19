using KnOwl.ControlPlane.Design.Storage;
using KnOwl.ControlPlane.Design.Core;

namespace KnOwl.ControlPlane.Application;

/// <inheritdoc />
internal sealed class EventInteractionService(IEventRepository repository, ContractDraftSchema drafts) : IEventInteractionService
{
    /// <inheritdoc />
    public Task<IReadOnlyList<EventDefinition>> GetAll(CancellationToken cancellationToken = default)
        => repository.GetAllWithVersions(cancellationToken);

    /// <inheritdoc />
    public Task<EventDefinition?> GetById(Guid id, bool includeVersions = false, CancellationToken cancellationToken = default)
        => repository.GetById(id, includeVersions, cancellationToken);

    /// <inheritdoc />
    public Task<EventVersion?> GetVersionById(Guid versionId, CancellationToken cancellationToken = default)
        => repository.GetVersionById(versionId, cancellationToken);

    /// <inheritdoc />
    public Task<bool> VersionExists(Guid eventId, string versionNumber, CancellationToken cancellationToken = default)
        => repository.VersionExists(eventId, versionNumber, cancellationToken);

    /// <inheritdoc />
    public Task Create(EventDefinition eventDefinition, CancellationToken cancellationToken = default)
    {
        foreach (var version in eventDefinition.Versions.Where(x => x.Status == ContractVersionStatus.Draft))
        {
            version.VersionNumber = string.Empty;
            version.PayloadSchemaJson = drafts.Prepare(version.PayloadSchemaJson);
        }
        return repository.Create(eventDefinition, cancellationToken);
    }

    /// <inheritdoc />
    public Task UpdateDefinition(Guid id, string name, string? description, DateTime updatedAtUtc, CancellationToken cancellationToken = default)
        => repository.UpdateDefinition(id, name, description, updatedAtUtc, cancellationToken);

    /// <inheritdoc />
    public Task AddVersion(Guid eventId, EventVersion version, CancellationToken cancellationToken = default)
    {
        if (version.Status == ContractVersionStatus.Draft)
        {
            version.VersionNumber = string.Empty;
            version.PayloadSchemaJson = drafts.Prepare(version.PayloadSchemaJson);
        }
        return repository.AddVersion(eventId, version, cancellationToken);
    }

    /// <inheritdoc />
    public async Task UpdateDraftVersion(Guid versionId, string payloadSchemaJson, string? comment, DateTime updatedAtUtc, CancellationToken cancellationToken = default)
    {
        var version = await repository.GetVersionById(versionId, cancellationToken)
            ?? throw new KeyNotFoundException($"Event version '{versionId}' was not found.");

        if (version.Status != ContractVersionStatus.Draft)
        {
            throw new InvalidOperationException("Only draft event versions can be edited.");
        }

        await repository.UpdateDraftVersion(versionId, payloadSchemaJson, comment, updatedAtUtc, cancellationToken);
    }

    /// <inheritdoc />
    public Task Delete(Guid id, CancellationToken cancellationToken = default)
        => repository.Delete(id, cancellationToken);
}

