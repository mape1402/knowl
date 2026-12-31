namespace KnOwl.Contracts.Auditing;

/// <summary>Records bounded product outcomes using the trusted scope rather than caller-supplied actors.</summary>
public sealed class KnOwlOperationAuditWriter(IKnOwlOperationAuditStore store, KnOwlAuditContext context)
{
    /// <summary>Appends a product outcome without recording exception details or arbitrary metadata.</summary>
    public Task RecordAsync(KnOwlAuditOperation operation, string result,
        CancellationToken cancellationToken = default, Guid? operationId = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return store.AppendAsync(new KnOwlOperationAuditEntryFactory(context).Create(operation, result, operationId), cancellationToken);
    }
}
