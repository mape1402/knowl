using KnOwl.Contracts.Auditing;
using global::WolfAuth;

namespace KnOwl.WolfAuth;

/// <summary>Projects committed WolfAuth evidence without copying its identity or governance persistence into KnOwl.</summary>
public sealed class KnOwlWolfAuthAuditSource(IWolfAuthAuditStore source) : IKnOwlIdentityAuditSource, IKnOwlOperationAuditPartition
{
    /// <summary>Ownership evidence remains read-only and is written exclusively by reusable WolfAuth governance.</summary>
    public bool CanAppend => false;

    /// <inheritdoc />
    public Task AppendAsync(KnOwlOperationAuditEntry entry, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("WolfAuth governance owns identity and ownership evidence.");

    /// <inheritdoc />
    public async Task<IReadOnlyList<KnOwlOperationAuditEntry>> ReadRecentAsync(int take, CancellationToken cancellationToken = default)
    {
        ValidateTake(take);
        var result = new List<KnOwlOperationAuditEntry>();
        foreach (var entry in await source.GetRecentAsync(take, cancellationToken))
        {
            if (entry.Action is not (WolfAuthAuditAction.ResourceOwnershipCreated or WolfAuthAuditAction.ResourceOwnershipTransferred) ||
                !entry.Metadata.TryGetValue("resourceKey", out var root) || !TryRoot(root, out var readPermission) ||
                !Guid.TryParse(entry.AuditId, out var id) || id == Guid.Empty) continue;
            // Legacy ownership records have no request correlation. Their retained event ID identifies that event only.
            var correlation = Guid.TryParse(entry.CorrelationId, out var supplied) && supplied != Guid.Empty ? supplied : id;
            result.Add(new()
            {
                Id = id, OperationId = id, CorrelationId = correlation, ActorId = Actor(entry),
                Action = entry.Action == WolfAuthAuditAction.ResourceOwnershipCreated ? "register" : "ownership-transfer",
                ResourceType = "ownership", ResourceId = root.Split('/')[2], ResourceKey = root, ViewPermission = readPermission,
                OccurredAtUtc = entry.OccurredAt.UtcDateTime, Result = entry.Succeeded ? "succeeded" : "denied"
            });
        }
        return result;
    }

    async Task<IReadOnlyList<KnOwlIdentityAuditEntry>> IKnOwlIdentityAuditSource.ReadRecentAsync(int take, CancellationToken cancellationToken)
    {
        ValidateTake(take);
        return (await source.GetRecentAsync(take, cancellationToken))
            .Where(entry => entry.Action is not (WolfAuthAuditAction.ResourceOwnershipCreated or WolfAuthAuditAction.ResourceOwnershipTransferred) &&
                Guid.TryParse(entry.CorrelationId, out var correlation) && correlation != Guid.Empty)
            .Select(entry => new KnOwlIdentityAuditEntry(entry.AuditId, Actor(entry), entry.Action.ToString(),
                entry.Succeeded ? "succeeded" : "denied", entry.OccurredAt.UtcDateTime, Guid.Parse(entry.CorrelationId!),
                entry.Metadata.TryGetValue("resourceKey", out var root) && TryRoot(root, out _) ? root : null)).ToArray();
    }

    private string Actor(WolfAuthAuditRecord entry) => entry.ActorSubjectId?.Value ?? entry.SubjectId?.Value ?? "system";

    private void ValidateTake(int take)
    {
        if (take is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(take));
    }

    private bool TryRoot(string root, out string readPermission)
    {
        var parts = root.Split('/');
        readPermission = parts.Length == 3 && parts[0] == "knowl" && Guid.TryParseExact(parts[2], "N", out var id) && id != Guid.Empty
            ? parts[1] switch
            {
                "event" => "knowl.events.read", "command" => "knowl.commands.read", "schema-type" => "knowl.schema-types.read",
                "metadata-field" => "knowl.metadata.read", "documentation-space" => "knowl.documentation.read", _ => ""
            } : "";
        return readPermission.Length > 0;
    }
}
