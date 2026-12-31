using KnOwl.ControlPlane.Design.Storage;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.Contracts.Auditing;

namespace KnOwl.ControlPlane.Application;

/// <inheritdoc />
internal sealed class ContractVersionPromotionService(
    IEventRepository events,
    ICommandRepository commands,
    IContractVersionTransitionPolicy transitionPolicy, KnOwlAuditContext? audit = null) : IContractVersionPromotionService
{
    /// <inheritdoc />
    public async Task TransitionEventVersion(Guid versionId, ContractVersionStatus targetStatus, CancellationToken cancellationToken = default)
    {
        var version = await events.GetVersionById(versionId, cancellationToken)
            ?? throw new KeyNotFoundException($"Event version '{versionId}' was not found.");

        transitionPolicy.EnsureCanTransition(version.Status, targetStatus);
        if (version.ActiveReviewId is not null) throw new InvalidOperationException("This version is reserved by an active review.");
        using var operation = targetStatus is ContractVersionStatus.Deprecated or ContractVersionStatus.Archived ? audit?.BeginOperation("promote") : null;
        await events.UpdateVersionStatus(versionId, targetStatus, DateTime.UtcNow, cancellationToken);
    }

    /// <inheritdoc />
    public async Task TransitionCommandVersion(Guid versionId, ContractVersionStatus targetStatus, CancellationToken cancellationToken = default)
    {
        var version = await commands.GetVersionById(versionId, cancellationToken)
            ?? throw new KeyNotFoundException($"Command version '{versionId}' was not found.");

        transitionPolicy.EnsureCanTransition(version.Status, targetStatus);
        if (version.ActiveReviewId is not null) throw new InvalidOperationException("This version is reserved by an active review.");
        using var operation = targetStatus is ContractVersionStatus.Deprecated or ContractVersionStatus.Archived ? audit?.BeginOperation("promote") : null;
        await commands.UpdateVersionStatus(versionId, targetStatus, DateTime.UtcNow, cancellationToken);
    }

    /// <inheritdoc />
    public IReadOnlyCollection<ContractVersionStatus> GetAllowedTargets(ContractVersionStatus currentStatus)
    {
        return transitionPolicy.GetAllowedTargets(currentStatus);
    }
}
