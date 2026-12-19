using KnOwl.ControlPlane.Design.Storage;
using KnOwl.ControlPlane.Design.Core;

namespace KnOwl.ControlPlane.Application;

/// <inheritdoc />
internal sealed class CommandInteractionService(ICommandRepository repository, ContractDraftSchema drafts) : ICommandInteractionService
{
    /// <inheritdoc />
    public Task<IReadOnlyList<CommandDefinition>> GetAll(CancellationToken cancellationToken = default)
        => repository.GetAllWithVersions(cancellationToken);

    /// <inheritdoc />
    public Task<CommandDefinition?> GetById(Guid id, bool includeVersions = false, CancellationToken cancellationToken = default)
        => repository.GetById(id, includeVersions, cancellationToken);

    /// <inheritdoc />
    public Task<CommandVersion?> GetVersionById(Guid versionId, CancellationToken cancellationToken = default)
        => repository.GetVersionById(versionId, cancellationToken);

    /// <inheritdoc />
    public Task<bool> VersionExists(Guid commandId, string versionNumber, CancellationToken cancellationToken = default)
        => repository.VersionExists(commandId, versionNumber, cancellationToken);

    /// <inheritdoc />
    public Task Create(CommandDefinition commandDefinition, CancellationToken cancellationToken = default)
    {
        foreach (var version in commandDefinition.Versions.Where(x => x.Status == ContractVersionStatus.Draft))
        {
            version.VersionNumber = string.Empty;
            version.PayloadSchemaJson = drafts.Prepare(version.PayloadSchemaJson);
            if (version.ReplyPayloadSchemaJson is not null) version.ReplyPayloadSchemaJson = drafts.Prepare(version.ReplyPayloadSchemaJson);
        }
        return repository.Create(commandDefinition, cancellationToken);
    }

    /// <inheritdoc />
    public Task UpdateDefinition(Guid id, string name, string? description, DateTime updatedAtUtc, CancellationToken cancellationToken = default)
        => repository.UpdateDefinition(id, name, description, updatedAtUtc, cancellationToken);

    /// <inheritdoc />
    public Task AddVersion(Guid commandId, CommandVersion version, CancellationToken cancellationToken = default)
    {
        if (version.Status == ContractVersionStatus.Draft)
        {
            version.VersionNumber = string.Empty;
            version.PayloadSchemaJson = drafts.Prepare(version.PayloadSchemaJson);
            if (version.ReplyPayloadSchemaJson is not null) version.ReplyPayloadSchemaJson = drafts.Prepare(version.ReplyPayloadSchemaJson);
        }
        return repository.AddVersion(commandId, version, cancellationToken);
    }

    /// <inheritdoc />
    public async Task UpdateDraftVersion(Guid versionId, string requestSchemaJson, string? replySchemaJson, string? comment, DateTime updatedAtUtc, CancellationToken cancellationToken = default)
    {
        var version = await repository.GetVersionById(versionId, cancellationToken)
            ?? throw new KeyNotFoundException($"Command version '{versionId}' was not found.");

        if (version.Status != ContractVersionStatus.Draft)
        {
            throw new InvalidOperationException("Only draft command versions can be edited.");
        }

        await repository.UpdateDraftVersion(versionId, requestSchemaJson, replySchemaJson, comment, updatedAtUtc, cancellationToken);
    }

    /// <inheritdoc />
    public Task Delete(Guid id, CancellationToken cancellationToken = default)
        => repository.Delete(id, cancellationToken);
}

