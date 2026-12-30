namespace KnOwl.Contracts.Authorization;

/// <summary>Filters owned roots before search, catalog projection or counts without creating command-attempt audit records.</summary>
public sealed class KnOwlResourceVisibility(IKnOwlAuthorizer? authorizer = null)
{
    /// <summary>Returns only roots whose canonical read permission and ownership are allowed.</summary>
    public async ValueTask<IReadOnlyList<T>> FilterAsync<T>(IEnumerable<T> source, KnOwlResourceKind kind,
        string permissionKey, Func<T, Guid> rootId, CancellationToken cancellationToken = default)
    {
        var visible = new List<T>();
        var keys = new KnOwlResourceKeyFactory();
        foreach (var item in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var decision = await (authorizer ?? new KnOwlDenyAuthorizer()).AuthorizeAsync(new()
                {
                    PermissionKey = permissionKey, ResourceKey = keys.Create(kind, rootId(item)), RecordAttempt = false
                }, cancellationToken);
                if (decision is { IsAllowed: true } && !string.IsNullOrWhiteSpace(decision.Reason)) visible.Add(item);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception) { /* An unverifiable root is not visible. */ }
        }
        return visible;
    }
}
