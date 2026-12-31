namespace KnOwl.Documentation.Application;

/// <summary>Resolves stored documentation ancestry to its owning space without accepting an owner from a client.</summary>
public sealed class DocumentationOwnershipResolver(IDocumentationInteractionService documentation)
{
    /// <summary>Resolves an existing space's public key to its persisted identifier.</summary>
    public async ValueTask<Guid?> FromSpaceKeyAsync(string key, CancellationToken cancellationToken = default)
        => (await documentation.GetSpaces(cancellationToken))
            .SingleOrDefault(space => string.Equals(space.Key, key, StringComparison.OrdinalIgnoreCase))?.Id;

    /// <summary>Resolves a topic's persisted parent space.</summary>
    public async ValueTask<Guid?> FromTopicAsync(Guid topicId, CancellationToken cancellationToken = default)
        => (await documentation.GetTopic(topicId, cancellationToken))?.SpaceId;

    /// <summary>Resolves a page through its persisted topic rather than a supplied space identifier.</summary>
    public async ValueTask<Guid?> FromPageAsync(Guid pageId, CancellationToken cancellationToken = default)
    {
        var page = await documentation.GetPage(pageId, cancellationToken: cancellationToken);
        return page is null ? null : await FromTopicAsync(page.TopicId, cancellationToken);
    }

    /// <summary>Resolves a stored version through its page and topic.</summary>
    public async ValueTask<Guid?> FromVersionAsync(Guid versionId, CancellationToken cancellationToken = default)
    {
        var rendered = await documentation.Render(versionId, cancellationToken);
        return rendered is null ? null : await FromPageAsync(rendered.Version.PageId, cancellationToken);
    }

    /// <summary>Resolves a stored asset through its actual version ancestry.</summary>
    public async ValueTask<Guid?> FromAssetAsync(Guid assetId, CancellationToken cancellationToken = default)
    {
        var asset = await documentation.GetAsset(assetId, cancellationToken);
        return asset is null ? null : await FromVersionAsync(asset.PageVersionId, cancellationToken);
    }
}
