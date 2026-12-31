using KnOwl.Contracts.Authorization;

namespace KnOwl.Contracts.Auditing;

/// <summary>Filters audit evidence by current permissions and canonical ownership before projection and limits.</summary>
public sealed class KnOwlAuditQueryService(IKnOwlOperationAuditStore store, IKnOwlAuthorizer? authorizer = null,
    IKnOwlIdentityAuditSource? identitySource = null)
{
    /// <summary>Queries or exports a recent visible window, with only related and independently authorized identity events.</summary>
    public async Task<IReadOnlyList<KnOwlAuditItem>> ReadAsync(KnOwlAuditQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Take is < 1 or > 100 || query.CorrelationId == Guid.Empty ||
            (query.ActorId is not null && (string.IsNullOrWhiteSpace(query.ActorId) || query.ActorId.Length > 128 || query.ActorId.Any(char.IsControl))))
            throw new ArgumentException("Audit queries require bounded identifiers and a take from one through one hundred.", nameof(query));
        if (!await Allowed("knowl.audit.read", null, cancellationToken)) throw new KnOwlAuthorizationException();
        if (query.ResourceKey is not null && !await Allowed(ReadPermission(query.ResourceKey), query.ResourceKey, cancellationToken))
            throw new KnOwlAuthorizationException();

        var operations = new List<KnOwlOperationAuditEntry>();
        var permissions = new Dictionary<(string, string?), bool>();
        foreach (var entry in await store.ReadRecentAsync(1000, cancellationToken))
        {
            if ((query.ActorId is not null && query.ActorId != entry.ActorId) ||
                (query.CorrelationId.HasValue && query.CorrelationId != entry.CorrelationId) ||
                (query.ResourceKey is not null && query.ResourceKey != entry.ResourceKey)) continue;
            var key = (entry.ViewPermission, entry.ResourceKey);
            if (!permissions.TryGetValue(key, out var visible))
                permissions[key] = visible = await Allowed(entry.ViewPermission, entry.ResourceKey, cancellationToken);
            if (visible) operations.Add(entry);
        }
        var result = operations.Select(entry => new KnOwlAuditItem(entry.Id.ToString("N"), "operation", entry.ActorId,
            entry.Action, entry.Result, entry.OccurredAtUtc, entry.CorrelationId, entry.OperationId,
            entry.ResourceType, entry.ResourceId, entry.ResourceKey, entry.VersionId, entry.ArtifactId)).ToList();

        if (query.IncludeIdentity && identitySource is not null && operations.Count > 0 &&
            await Allowed("knowl.security.read", null, cancellationToken))
        {
            foreach (var entry in await identitySource.ReadRecentAsync(1000, cancellationToken))
            {
                if (!operations.Any(operation => operation.ActorId == entry.ActorId && operation.CorrelationId == entry.CorrelationId &&
                    (entry.ResourceKey is null || entry.ResourceKey == operation.ResourceKey))) continue;
                result.Add(new(entry.Id, "identity", entry.ActorId, entry.Action, entry.Result, entry.OccurredAtUtc, entry.CorrelationId));
            }
        }
        return result.OrderByDescending(entry => entry.OccurredAtUtc).Take(query.Take).ToArray();
    }

    private async ValueTask<bool> Allowed(string permission, string? resource, CancellationToken cancellationToken)
    {
        if (authorizer is null || !permission.StartsWith("knowl.", StringComparison.Ordinal)) return false;
        try
        {
            var decision = await authorizer.AuthorizeAsync(new()
            { PermissionKey = permission, ResourceKey = resource, RecordAttempt = false }, cancellationToken);
            return decision is { IsAllowed: true } && !string.IsNullOrWhiteSpace(decision.Reason);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return false; }
    }

    private string ReadPermission(string resourceKey)
    {
        var segments = resourceKey.Split('/');
        if (segments.Length != 3 || segments[0] != "knowl" || !Guid.TryParseExact(segments[2], "N", out _))
            throw new ArgumentException("A canonical KnOwl resource key is required.", nameof(resourceKey));
        return segments[1] switch
        {
            "event" => "knowl.events.read", "command" => "knowl.commands.read", "schema-type" => "knowl.schema-types.read",
            "metadata-field" => "knowl.metadata.read", "documentation-space" => "knowl.documentation.read",
            _ => throw new ArgumentException("Unknown KnOwl ownership root.", nameof(resourceKey))
        };
    }
}
