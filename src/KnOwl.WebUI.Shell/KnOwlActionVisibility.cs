using KnOwl.Contracts.Authorization;

namespace KnOwl.WebUI.Shell;

/// <summary>Caches visibility-only decisions within one rendered request without authorizing future commands.</summary>
public sealed class KnOwlActionVisibility(IKnOwlAuthorizer? authorizer = null)
{
    private readonly Dictionary<string, bool> _decisions = new(StringComparer.Ordinal);

    /// <summary>Checks the same effective permission used by the server while avoiding duplicate rendering queries.</summary>
    public async ValueTask<bool> CanAsync(string permissionKey, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(permissionKey)) return false;
        if (_decisions.TryGetValue(permissionKey, out var allowed)) return allowed;
        try
        {
            var result = await (authorizer ?? new KnOwlDenyAuthorizer()).AuthorizeAsync(
                new() { PermissionKey = permissionKey, RecordAttempt = false }, cancellationToken);
            allowed = result is { IsAllowed: true } && !string.IsNullOrWhiteSpace(result.Reason);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { allowed = false; }
        _decisions[permissionKey] = allowed;
        return allowed;
    }
}
