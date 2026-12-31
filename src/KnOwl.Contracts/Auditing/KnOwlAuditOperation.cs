namespace KnOwl.Contracts.Auditing;

/// <summary>Describes server-selected operation identifiers without retaining business payloads or credentials.</summary>
/// <param name="Action">The product action, separate from sign-in and session activity.</param>
/// <param name="ResourceType">The product resource category.</param>
/// <param name="ResourceId">The product resource identifier.</param>
/// <param name="ViewPermission">The permission required to view this resource's audit.</param>
/// <param name="ResourceKey">The canonical owning root, or null for a global resource.</param>
/// <param name="VersionId">The affected version identifier when available.</param>
/// <param name="ArtifactId">The affected artifact identifier when available.</param>
public sealed record KnOwlAuditOperation(string Action, string ResourceType, string ResourceId,
    string ViewPermission, string? ResourceKey = null, string? VersionId = null, string? ArtifactId = null)
{
    internal void Validate()
    {
        if (!IsKnownAction(Action))
            throw new ArgumentException("Only KnOwl product operations belong in operation audit.");
        if (!Identifier(ResourceType, 64) || !Identifier(ResourceId, 128) ||
            !Identifier(ViewPermission, 128) || !ViewPermission.StartsWith("knowl.", StringComparison.Ordinal) ||
            (ResourceKey is not null && (!Identifier(ResourceKey, 192) || !ResourceKey.StartsWith("knowl/", StringComparison.Ordinal))) ||
            (VersionId is not null && !Identifier(VersionId, 128)) || (ArtifactId is not null && !Identifier(ArtifactId, 128)))
            throw new ArgumentException("Audit references must be bounded product identifiers.");
    }

    internal static bool IsKnownAction(string action) => action is "create" or "edit" or "delete" or "submit"
        or "review" or "approve" or "reject" or "abort" or "apply" or "promote" or "release" or "distribute"
        or "publish" or "withdraw" or "ownership-transfer" or "register" or "import" or "read" or "query" or "export";

    private bool Identifier(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= maximum && !value.Any(char.IsWhiteSpace) && !value.Any(char.IsControl);
}
