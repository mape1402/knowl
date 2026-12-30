using KnOwl.Contracts.Authorization;
namespace KnOwl.ControlPlane.WebUI.ButterMorph;

using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Storage;
using global::ButterMorph.SchemaDesign;
using global::ButterMorph.Web.Razor;

/// <summary>
/// Supplies read-only contract payload schemas to ButterMorph's schema viewer.
/// </summary>
public sealed class KnOwlPayloadSchemaViewerHost(
    IEventInteractionService events,
    ICommandInteractionService commands,
    IContractArtifactRepository artifacts,
    IContractReviewService? reviews = null,
    ISchemaTypeInteractionService? schemaTypes = null,
    IContractFieldMetadataInteractionService? metadataFields = null,
    IKnOwlAuthorizer? authorizer = null) : IButterMorphPayloadSchemaViewerHost
{
    /// <inheritdoc />
    public async Task<ButterMorphPayloadSchemaViewerLoadResult> Load(ButterMorphPayloadSchemaViewerLoadRequest request)
    {
        await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer()).RequireAsync(ViewerPermission(request.ContextKey));
        var contextKey = request.ContextKey ?? string.Empty;
        if (TryReadCatalogContext(contextKey, "type-version:view:", out var typeId, out var typeVersionId) && schemaTypes is not null)
        {
            await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer())
                .RequireResourceAsync(ViewerPermission(request.ContextKey), KnOwlResourceKind.SchemaType, typeId);
            var type = await schemaTypes.GetById(typeId, includeVersions: true);
            var version = type?.Versions.FirstOrDefault(x => x.Id == typeVersionId);
            if (type is null || version is null) return CreateResult(null, "Data type version was not found.");
            return KnOwlCatalogSchemaViewer.ForType(KnOwlButterMorphDefinitionMapper.ToDefinition(type, version));
        }
        if (TryReadCatalogContext(contextKey, "field-version:view:", out var fieldId, out var fieldVersionId) && metadataFields is not null)
        {
            await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer())
                .RequireResourceAsync(ViewerPermission(request.ContextKey), KnOwlResourceKind.MetadataField, fieldId);
            var field = await metadataFields.GetById(fieldId, includeVersions: true);
            var version = field?.Versions.FirstOrDefault(x => x.Id == fieldVersionId);
            if (field is null || version is null) return CreateResult(null, "Custom field version was not found.");
            return KnOwlCatalogSchemaViewer.ForField(KnOwlButterMorphDefinitionMapper.ToDefinition(field, version));
        }
        if (contextKey.StartsWith("review:view:", StringComparison.OrdinalIgnoreCase))
        {
            var parts = contextKey["review:view:".Length..].Split(':', 2);
            if (parts.Length != 2 || !Guid.TryParse(parts[1], out var reviewId) || reviews is null)
                return CreateResult(null, "Review context was not recognized.");
            var review = await reviews.Get(reviewId);
            if (review is null) return CreateResult(null, "Review snapshot was not found.");
            await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer())
                .RequireResourceAsync(ViewerPermission(request.ContextKey), RootKind(review.Kind), review.DefinitionId);
            if (review.Kind == ContractArtifactType.Event) return CreateResult(review.PayloadSchemaJson, "Review payload was not found.", review.VersionNumber);
            var payload = CommandArtifactPayloadDocument.Read(review.PayloadSchemaJson);
            return CreateResult(parts[0] == "reply" ? payload.ReplyPayloadSchemaJson : payload.RequestPayloadSchemaJson, "This Command has no reply schema.", review.VersionNumber);
        }
        if (KnOwlButterMorphContext.TryReadGuid(contextKey, "event-version:view:", out var eventVersionId))
        {
            var version = await events.GetVersionById(eventVersionId);
            if (version is not null)
                await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer())
                    .RequireResourceAsync(ViewerPermission(request.ContextKey), KnOwlResourceKind.EventDefinition, version.EventDefinitionId);
            return CreateResult(version?.PayloadSchemaJson, "Event schema was not found.", version?.VersionNumber);
        }

        if (KnOwlButterMorphContext.TryReadGuid(contextKey, "command-version-request:view:", out var commandRequestVersionId))
        {
            var version = await commands.GetVersionById(commandRequestVersionId);
            if (version is not null)
                await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer())
                    .RequireResourceAsync(ViewerPermission(request.ContextKey), KnOwlResourceKind.CommandDefinition, version.CommandDefinitionId);
            return CreateResult(version?.PayloadSchemaJson, "Command request schema was not found.", version?.VersionNumber);
        }

        if (KnOwlButterMorphContext.TryReadGuid(contextKey, "command-version-reply:view:", out var commandReplyVersionId))
        {
            var version = await commands.GetVersionById(commandReplyVersionId);
            if (version is not null)
                await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer())
                    .RequireResourceAsync(ViewerPermission(request.ContextKey), KnOwlResourceKind.CommandDefinition, version.CommandDefinitionId);
            return CreateResult(version?.ReplyPayloadSchemaJson, "Command reply schema was not found.", version?.VersionNumber);
        }

        if (TryReadArtifactContext(contextKey, out var artifactPart, out var artifactId))
        {
            return await LoadArtifactSchema(artifactId, artifactPart);
        }

        return new ButterMorphPayloadSchemaViewerLoadResult
        {
            JsonSchema = "{}",
            Message = "Schema context was not recognized."
        };
    }

    private async Task<ButterMorphPayloadSchemaViewerLoadResult> LoadArtifactSchema(Guid artifactId, string artifactPart)
    {
        var artifact = await artifacts.GetById(artifactId);
        if (artifact is null)
        {
            return CreateResult(null, "Artifact schema was not found.");
        }
        await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer())
            .RequireResourceAsync("knowl.artifacts.read", RootKind(artifact.ArtifactType), artifact.DefinitionId);

        if (artifact.ArtifactType == ContractArtifactType.Command)
        {
            var payload = CommandArtifactPayloadDocument.Read(artifact.PayloadSchemaJson);
            if (string.Equals(artifactPart, "reply", StringComparison.OrdinalIgnoreCase))
            {
                return CreateResult(payload.ReplyPayloadSchemaJson, "Command reply schema was not found.", artifact.VersionNumber);
            }

            return CreateResult(payload.RequestPayloadSchemaJson, "Command request schema was not found.", artifact.VersionNumber);
        }

        return CreateResult(artifact.PayloadSchemaJson, "Artifact schema was not found.", artifact.VersionNumber);
    }

    private static ButterMorphPayloadSchemaViewerLoadResult CreateResult(string? payloadSchemaJson, string missingMessage, string? versionNumber = null)
    {
        if (string.IsNullOrWhiteSpace(payloadSchemaJson))
        {
            return new ButterMorphPayloadSchemaViewerLoadResult
            {
                JsonSchema = "{}",
                Message = missingMessage
            };
        }

        var definition = ReadDefinition(payloadSchemaJson);
        if (definition is not null) definition.Version = string.IsNullOrWhiteSpace(versionNumber) ? "Draft" : versionNumber;
        return new ButterMorphPayloadSchemaViewerLoadResult
        {
            Definition = definition,
            JsonSchema = payloadSchemaJson,
            Message = string.Empty
        };
    }

    private static PayloadSchemaDefinition? ReadDefinition(string payloadSchemaJson)
        => KnOwlButterMorphDefinitionMapper.TryReadPayloadDefinition(payloadSchemaJson, out var definition)
            ? definition
            : null;

    private static bool TryReadArtifactContext(string contextKey, out string part, out Guid artifactId)
    {
        part = string.Empty;
        artifactId = Guid.Empty;
        const string prefix = "artifact:view:";
        if (!contextKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var parts = contextKey[prefix.Length..].Split(':', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 2 || !Guid.TryParse(parts[1], out artifactId))
        {
            return false;
        }

        part = parts[0];
        return true;
    }

    private static bool TryReadCatalogContext(string contextKey, string prefix, out Guid definitionId, out Guid versionId)
    {
        definitionId = versionId = Guid.Empty;
        if (!contextKey.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        var parts = contextKey[prefix.Length..].Split(':');
        return parts.Length == 2 && Guid.TryParse(parts[0], out definitionId) && Guid.TryParse(parts[1], out versionId);
    }

    private KnOwlResourceKind RootKind(ContractArtifactType kind) => kind switch
    {
        ContractArtifactType.Event => KnOwlResourceKind.EventDefinition,
        ContractArtifactType.Command or ContractArtifactType.CommandRequest or ContractArtifactType.CommandReply => KnOwlResourceKind.CommandDefinition,
        _ => throw new KnOwlAuthorizationException()
    };

    private string ViewerPermission(string? context)
    {
        var kind = (context ?? string.Empty).Split(':')[0];
        if (kind.StartsWith("event", StringComparison.OrdinalIgnoreCase)) return "knowl.events.read";
        if (kind.StartsWith("command", StringComparison.OrdinalIgnoreCase)) return "knowl.commands.read";
        if (kind.StartsWith("type-version", StringComparison.OrdinalIgnoreCase)) return "knowl.schema-types.read";
        if (kind.StartsWith("metadata", StringComparison.OrdinalIgnoreCase)) return "knowl.metadata.read";
        if (kind.StartsWith("review", StringComparison.OrdinalIgnoreCase)) return "knowl.reviews.read";
        return "knowl.artifacts.read";
    }
}
