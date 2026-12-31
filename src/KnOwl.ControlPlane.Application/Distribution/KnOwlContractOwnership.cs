using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Authorization;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Distribution.Storage;

namespace KnOwl.ControlPlane.Application;

/// <summary>Resolves release members to original definitions and delegates every ownership decision to the host.</summary>
public sealed class KnOwlContractOwnership(IContractArtifactRepository? artifacts = null, IKnOwlAuthorizer? authorizer = null)
{
    /// <summary>Resolves selected persisted artifacts without trusting definition hints in a request.</summary>
    public async ValueTask<IReadOnlyList<string>?> GetArtifactKeysAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken = default)
    {
        var keys = new List<string>();
        foreach (var id in ids.Distinct())
        {
            var artifact = await (artifacts ?? throw new InvalidOperationException("Artifact source is not configured.")).GetById(id, cancellationToken);
            if (artifact is null) return null;
            keys.Add(new KnOwlResourceKeyFactory().Create(artifact.ArtifactType, artifact.DefinitionId));
        }
        return keys.Distinct(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Resolves a fully loaded release through authoritative artifact relationships.</summary>
    public async ValueTask<IReadOnlyList<string>?> GetReleaseKeysAsync(ContractRelease release, CancellationToken cancellationToken = default)
    {
        var keys = new List<string>();
        foreach (var item in release.Items)
        {
            var artifact = item.Artifact ?? (artifacts is null ? null : await artifacts.GetById(item.ArtifactId, cancellationToken));
            if (artifact is null) return null;
            keys.Add(new KnOwlResourceKeyFactory().Create(artifact.ArtifactType, artifact.DefinitionId));
        }
        return keys.Distinct(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Rejects selected foreign artifacts before a create/distribution service can mutate state.</summary>
    public async ValueTask RequireArtifactsAsync(IEnumerable<Guid> ids, string permission, CancellationToken cancellationToken = default)
        => await RequireKeysAsync(await GetArtifactKeysAsync(ids, cancellationToken), permission, cancellationToken);

    /// <summary>Rejects a release containing any unverifiable or foreign owning root before an operation.</summary>
    public async ValueTask RequireReleaseAsync(ContractRelease release, string permission, CancellationToken cancellationToken = default)
        => await RequireKeysAsync(await GetReleaseKeysAsync(release, cancellationToken), permission, cancellationToken);

    /// <summary>Checks every release member without generating operation-attempt audit events while rendering lists.</summary>
    public async ValueTask<bool> IsVisibleAsync(ContractRelease release, CancellationToken cancellationToken = default)
    {
        try
        {
            var keys = await GetReleaseKeysAsync(release, cancellationToken);
            if (keys is null) return false;
            if (keys.Count > 0) return (await new KnOwlResourceVisibility(authorizer).FilterAsync(keys,
                "knowl.releases.read", key => key, cancellationToken)).Count == keys.Count;
            var result = await (authorizer ?? new KnOwlDenyAuthorizer()).AuthorizeAsync(new()
                { PermissionKey = "knowl.releases.read", RecordAttempt = false }, cancellationToken);
            return result is { IsAllowed: true } && !string.IsNullOrWhiteSpace(result.Reason);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return false; }
    }

    private async ValueTask RequireKeysAsync(IReadOnlyList<string>? keys, string permission, CancellationToken cancellationToken)
    {
        if (keys is null) throw new KnOwlAuthorizationException();
        IEnumerable<KnOwlOperationRequirement> requirements = keys.Count == 0 ? [new(permission)] :
            keys.Select(key => new KnOwlOperationRequirement(permission).WithResource(_ => key));
        var decision = await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer()).CheckAsync(requirements, [], cancellationToken);
        if (!decision.IsAllowed) throw new KnOwlAuthorizationException();
    }
}
