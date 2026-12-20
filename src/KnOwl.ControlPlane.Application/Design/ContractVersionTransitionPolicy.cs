using KnOwl.ControlPlane.Design.Core;

namespace KnOwl.ControlPlane.Application;

/// <inheritdoc />
internal sealed class ContractVersionTransitionPolicy : IContractVersionTransitionPolicy
{
    private static readonly IReadOnlyDictionary<ContractVersionStatus, ContractVersionStatus[]> Transitions =
        new Dictionary<ContractVersionStatus, ContractVersionStatus[]>
        {
            [ContractVersionStatus.Draft] = [ContractVersionStatus.Abandoned]
        };
    /// <inheritdoc />
    public bool CanTransition(ContractVersionStatus from, ContractVersionStatus to)
    {
        return Transitions.TryGetValue(from, out var allowed) && allowed.Contains(to);
    }

    /// <inheritdoc />
    public IReadOnlyCollection<ContractVersionStatus> GetAllowedTargets(ContractVersionStatus from)
    {
        return Transitions.TryGetValue(from, out var allowed) ? allowed : [];
    }

    /// <inheritdoc />
    public void EnsureCanTransition(ContractVersionStatus from, ContractVersionStatus to)
    {
        if (CanTransition(from, to))
        {
            return;
        }

        var allowed = string.Join(", ", GetAllowedTargets(from));
        throw new InvalidOperationException($"Transition from '{from}' to '{to}' is not allowed. Allowed targets: [{allowed}].");
    }
}

