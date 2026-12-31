namespace KnOwl.Contracts.Auditing;

/// <summary>Identifies a host operation store or a read-only projection of committed governance outcomes.</summary>
public interface IKnOwlOperationAuditPartition : IKnOwlOperationAuditStore
{
    /// <summary>Gets whether this partition accepts native KnOwl operation events.</summary>
    bool CanAppend => true;
}
