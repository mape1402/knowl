namespace KnOwl.Contracts.Auditing;

/// <summary>Creates the same allowlisted evidence for persistence hooks and explicit host boundaries.</summary>
public sealed class KnOwlOperationAuditEntryFactory(KnOwlAuditContext context)
{
    /// <summary>Captures the trusted actor, operation scope, correlation and product references at observation time.</summary>
    public KnOwlOperationAuditEntry Create(KnOwlAuditOperation operation, string result = "succeeded", Guid? operationId = null)
    {
        ArgumentNullException.ThrowIfNull(operation);
        operation = operation with { Action = context.CurrentAction ?? operation.Action };
        operation.Validate();
        if (result is not ("attempted" or "succeeded" or "failed" or "denied" or "cancelled") || operationId == Guid.Empty)
            throw new ArgumentException("Unknown audit outcome or empty operation identity.");
        return new()
        {
            OperationId = operationId ?? context.CurrentOperationId ?? Guid.NewGuid(), ActorId = context.ActorId,
            CorrelationId = context.CorrelationId, OccurredAtUtc = DateTime.UtcNow,
            Action = operation.Action, ResourceType = operation.ResourceType, ResourceId = operation.ResourceId,
            ResourceKey = operation.ResourceKey, ViewPermission = operation.ViewPermission,
            VersionId = operation.VersionId, ArtifactId = operation.ArtifactId, Result = result
        };
    }
}
