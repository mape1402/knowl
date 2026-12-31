using KnOwl.Auditing.Http;
using KnOwl.Contracts.Artifacts;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Api.Mapping;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Application.Distribution.Artifacts;
using KnOwl.ControlPlane.Application.Distribution.Catalog;
using KnOwl.ControlPlane.Application.Distribution.ReleaseBundles;
using KnOwl.ControlPlane.Application.Distribution.Security;
using KnOwl.Contracts.Authorization;
using KnOwl.Contracts.Features;
using KnOwl.ControlPlane.Design.Core;
using KnOwl.ControlPlane.Distribution.Core;
using KnOwl.ControlPlane.Distribution.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace KnOwl.ControlPlane.Api;

/// <summary>
/// Maps the KnOwl Control Plane REST API surface.
/// </summary>
public static class KnOwlControlPlaneApiEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps Control Plane REST endpoints under <c>/api/v1/control-plane</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapKnOwlControlPlaneApi(this IEndpointRouteBuilder endpoints, string? authorizationPolicy = null)
        => endpoints.MapKnOwlControlPlaneApi(new KnOwlApiAuthorizationOptions { FallbackPolicy = authorizationPolicy }, null);

    /// <summary>
    /// Maps Control Plane REST endpoints under <c>/api/v1/control-plane</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapKnOwlControlPlaneApi(this IEndpointRouteBuilder endpoints, KnOwlApiAuthorizationOptions? authorization)
        => endpoints.MapKnOwlControlPlaneApi(authorization, null);

    /// <summary>
    /// Maps Control Plane REST endpoints under <c>/api/v1/control-plane</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapKnOwlControlPlaneApi(
        this IEndpointRouteBuilder endpoints,
        KnOwlApiAuthorizationOptions? authorization,
        KnOwlContractCatalogOptions? contractCatalog)
    {
        authorization ??= new KnOwlApiAuthorizationOptions();
        contractCatalog ??= new KnOwlContractCatalogOptions();
        var api = endpoints.MapGroup("/api/v1/control-plane")
            .WithTags("KnOwl Control Plane API")
            .AddEndpointFilter<KnOwlControlPlaneAuthorizationFilter>();
        if (!string.IsNullOrWhiteSpace(authorization.FallbackPolicy))
        {
            api.RequireAuthorization(authorization.FallbackPolicy);
        }

        api.MapKnOwlAudit();

        MapSchemaTypes(api, authorization);
        MapMetadataFields(api, authorization);
        MapEvents(api, authorization);
        MapCommands(api, authorization);
        api.MapKnOwlContractReviews(authorization);
        api.MapKnOwlRegistry(authorization);
        if (contractCatalog.Enabled)
        {
            MapArtifacts(api, authorization);
        }
        MapRuntimeEnvironments(api, authorization);
        MapRuntimeNodes(api, authorization);
        MapReleases(api, authorization);

        return endpoints;
    }

    private static void MapSchemaTypes(RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/schema-types").WithTags("KnOwl Control Plane Schema Types");

        group.MapGet("/", async ([FromServices] ISchemaTypeInteractionService service, CancellationToken cancellationToken,
            [FromServices] IKnOwlAuthorizer? authorizer = null)
            => Results.Ok((await new KnOwlResourceVisibility(authorizer).FilterAsync(await service.GetAll(cancellationToken),
                KnOwlResourceKind.SchemaType, "knowl.schema-types.read", item => item.Id, cancellationToken)).Select(x => x.ToResponse())))
            .RequireKnOwlOperation(authorization, nameof(authorization.SchemaTypesReadPolicy), "knowl.schema-types.read");

        group.MapGet("/{id:guid}", async (Guid id, [FromServices] ISchemaTypeInteractionService service, CancellationToken cancellationToken)
            => await service.GetById(id, includeVersions: true, cancellationToken) is { } item
                ? Results.Ok(item.ToResponse())
                : Results.NotFound())
            .RequireKnOwlOperation(authorization, nameof(authorization.SchemaTypesReadPolicy), "knowl.schema-types.read");

        group.MapPost("/", async ([FromBody] CreateSchemaTypeRequest request, [FromServices] ISchemaTypeInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.KeyExists(request.Key, cancellationToken: cancellationToken))
            {
                return Conflict($"Schema type key '{request.Key}' already exists.");
            }

            var item = new SchemaTypeDefinition
            {
                Key = request.Key.Trim(),
                Name = request.Name.Trim(),
                Description = request.Description,
                IsActive = request.IsActive,
                Versions =
                {
                    new SchemaTypeVersion
                    {
                        VersionNumber = request.VersionNumber.Trim(),
                        DefinitionJson = request.DefinitionJson,
                        Comment = request.Comment,
                        IsActive = request.IsActive
                    }
                }
            };

            await service.Create(item, cancellationToken);
            return Results.Created($"/api/v1/control-plane/schema-types/{item.Id}", item.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.SchemaTypesWritePolicy), "knowl.schema-types.write");

        group.MapPut("/{id:guid}", async (Guid id, [FromBody] UpdateSchemaTypeRequest request, [FromServices] ISchemaTypeInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            if (await service.KeyExists(request.Key, id, cancellationToken))
            {
                return Conflict($"Schema type key '{request.Key}' already exists.");
            }

            await service.UpdateDefinition(id, request.Key.Trim(), request.Name.Trim(), request.Description, request.IsActive, DateTime.UtcNow, cancellationToken);
            var updated = await service.GetById(id, includeVersions: true, cancellationToken);
            return Results.Ok(updated!.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.SchemaTypesWritePolicy), "knowl.schema-types.write");

        group.MapPost("/{id:guid}/versions", async (Guid id, [FromBody] CreateSchemaTypeVersionRequest request, [FromServices] ISchemaTypeInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            if (await service.VersionExists(id, request.VersionNumber, cancellationToken))
            {
                return Conflict($"Schema type version '{request.VersionNumber}' already exists.");
            }

            var version = new SchemaTypeVersion
            {
                SchemaTypeDefinitionId = id,
                VersionNumber = request.VersionNumber.Trim(),
                DefinitionJson = request.DefinitionJson,
                Comment = request.Comment,
                IsActive = request.IsActive
            };
            await service.AddVersion(id, version, cancellationToken);
            return Results.Created($"/api/v1/control-plane/schema-types/{id}/versions/{version.Id}", version.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.SchemaTypesWritePolicy), "knowl.schema-types.write");

        group.MapPatch("/{id:guid}/versions/{versionId:guid}/active", async (Guid id, Guid versionId, [FromBody] SetVersionActiveRequest request, [FromServices] ISchemaTypeInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            await service.SetVersionActive(id, versionId, request.IsActive, DateTime.UtcNow, cancellationToken);
            return Results.NoContent();
        }).RequireKnOwlOperation(authorization, nameof(authorization.SchemaTypesWritePolicy), "knowl.schema-types.write");
    }

    private static void MapMetadataFields(RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/metadata-fields").WithTags("KnOwl Control Plane Metadata Fields");

        group.MapGet("/", async ([FromServices] IContractFieldMetadataInteractionService service, CancellationToken cancellationToken,
            [FromServices] IKnOwlAuthorizer? authorizer = null)
            => Results.Ok((await new KnOwlResourceVisibility(authorizer).FilterAsync(await service.GetAll(cancellationToken),
                KnOwlResourceKind.MetadataField, "knowl.metadata.read", item => item.Id, cancellationToken)).Select(x => x.ToResponse())))
            .RequireKnOwlOperation(authorization, nameof(authorization.MetadataReadPolicy), "knowl.metadata.read");

        group.MapGet("/{id:guid}", async (Guid id, [FromServices] IContractFieldMetadataInteractionService service, CancellationToken cancellationToken)
            => await service.GetById(id, includeVersions: true, cancellationToken) is { } item
                ? Results.Ok(item.ToResponse())
                : Results.NotFound())
            .RequireKnOwlOperation(authorization, nameof(authorization.MetadataReadPolicy), "knowl.metadata.read");

        group.MapPost("/", async ([FromBody] CreateMetadataFieldRequest request, [FromServices] IContractFieldMetadataInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.KeyExists(request.Key, cancellationToken: cancellationToken))
            {
                return Conflict($"Metadata field key '{request.Key}' already exists.");
            }

            var item = new ContractFieldMetadataDefinition
            {
                Key = request.Key.Trim(),
                Name = request.Name.Trim(),
                Description = request.Description,
                IsActive = request.IsActive,
                Versions =
                {
                    new ContractFieldMetadataVersion
                    {
                        VersionNumber = request.VersionNumber.Trim(),
                        DefinitionJson = request.DefinitionJson,
                        Comment = request.Comment,
                        IsActive = request.IsActive
                    }
                }
            };

            await service.Create(item, cancellationToken);
            return Results.Created($"/api/v1/control-plane/metadata-fields/{item.Id}", item.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.MetadataWritePolicy), "knowl.metadata.write");

        group.MapPut("/{id:guid}", async (Guid id, [FromBody] UpdateMetadataFieldRequest request, [FromServices] IContractFieldMetadataInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            if (await service.KeyExists(request.Key, id, cancellationToken))
            {
                return Conflict($"Metadata field key '{request.Key}' already exists.");
            }

            await service.UpdateDefinition(id, request.Key.Trim(), request.Name.Trim(), request.Description, request.IsActive, DateTime.UtcNow, cancellationToken);
            var updated = await service.GetById(id, includeVersions: true, cancellationToken);
            return Results.Ok(updated!.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.MetadataWritePolicy), "knowl.metadata.write");

        group.MapPut("/{id:guid}/versions", async (Guid id, [FromBody] UpsertMetadataFieldVersionRequest request, [FromServices] IContractFieldMetadataInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            var version = new ContractFieldMetadataVersion
            {
                ContractFieldMetadataDefinitionId = id,
                VersionNumber = request.VersionNumber.Trim(),
                DefinitionJson = request.DefinitionJson,
                Comment = request.Comment,
                IsActive = request.IsActive
            };
            await service.UpsertVersion(id, version, cancellationToken);
            return Results.Ok(version.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.MetadataWritePolicy), "knowl.metadata.write");

        group.MapPatch("/{id:guid}/versions/{versionId:guid}/active", async (Guid id, Guid versionId, [FromBody] SetVersionActiveRequest request, [FromServices] IContractFieldMetadataInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            await service.SetVersionActive(id, versionId, request.IsActive, DateTime.UtcNow, cancellationToken);
            return Results.NoContent();
        }).RequireKnOwlOperation(authorization, nameof(authorization.MetadataWritePolicy), "knowl.metadata.write");
    }

    private static void MapEvents(RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/events").WithTags("KnOwl Control Plane Events");

        group.MapGet("/", async ([FromServices] IEventInteractionService service, CancellationToken cancellationToken,
            [FromServices] IKnOwlAuthorizer? authorizer = null)
            => Results.Ok((await new KnOwlResourceVisibility(authorizer).FilterAsync(await service.GetAll(cancellationToken),
                KnOwlResourceKind.EventDefinition, "knowl.events.read", item => item.Id, cancellationToken)).Select(x => x.ToResponse())))
            .RequireKnOwlOperation(authorization, nameof(authorization.EventsReadPolicy), "knowl.events.read");

        group.MapGet("/{id:guid}", async (Guid id, [FromServices] IEventInteractionService service, CancellationToken cancellationToken)
            => await service.GetById(id, includeVersions: true, cancellationToken) is { } item
                ? Results.Ok(item.ToResponse())
                : Results.NotFound())
            .RequireKnOwlOperation(authorization, nameof(authorization.EventsReadPolicy), "knowl.events.read");

        group.MapPost("/", async ([FromBody] CreateEventRequest request, [FromServices] IEventInteractionService service, CancellationToken cancellationToken) =>
        {
            var item = new EventDefinition
            {
                Key = request.Key.Trim(),
                Name = request.Name.Trim(),
                Description = request.Description,
                Versions =
                {
                    new EventVersion
                    {
                        VersionNumber = string.Empty,
                        PayloadSchemaJson = request.PayloadSchemaJson,
                        Comment = request.Comment
                    }
                }
            };

            await service.Create(item, cancellationToken);
            return Results.Created($"/api/v1/control-plane/events/{item.Id}", item.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.EventsWritePolicy), "knowl.events.write");

        group.MapPut("/{id:guid}", async (Guid id, [FromBody] UpdateEventRequest request, [FromServices] IEventInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            await service.UpdateDefinition(id, request.Name.Trim(), request.Description, DateTime.UtcNow, cancellationToken);
            var updated = await service.GetById(id, includeVersions: true, cancellationToken);
            return Results.Ok(updated!.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.EventsWritePolicy), "knowl.events.write");

        group.MapPost("/{id:guid}/versions", async (Guid id, [FromBody] CreateEventVersionRequest request, [FromServices] IEventInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            var version = new EventVersion
            {
                EventDefinitionId = id,
                VersionNumber = string.Empty,
                PayloadSchemaJson = request.PayloadSchemaJson,
                Comment = request.Comment
            };
            await service.AddVersion(id, version, cancellationToken);
            return Results.Created($"/api/v1/control-plane/events/{id}/versions/{version.Id}", version.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.EventsWritePolicy), "knowl.contract-versions.create");

        group.MapPost("/{id:guid}/versions/{versionId:guid}/transition", async (Guid id, Guid versionId, [FromBody] TransitionVersionRequest request, [FromServices] IEventInteractionService events, [FromServices] IContractVersionPromotionService promotion, CancellationToken cancellationToken) =>
        {
            var definition = await events.GetById(id, includeVersions: true, cancellationToken);
            if (definition is null || definition.Versions.All(version => version.Id != versionId))
            {
                return Results.NotFound();
            }

            try { await promotion.TransitionEventVersion(versionId, request.TargetStatus, cancellationToken); return Results.NoContent(); }
            catch (InvalidOperationException ex) { return Conflict(ex.Message); }
        }).RequireKnOwlTransition(authorization, nameof(authorization.EventsWritePolicy));

        group.MapDelete("/{id:guid}", async (Guid id, [FromServices] IEventInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            await service.Delete(id, cancellationToken);
            return Results.NoContent();
        }).RequireKnOwlOperation(authorization, nameof(authorization.EventsWritePolicy), "knowl.events.write");
    }

    private static void MapCommands(RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/commands").WithTags("KnOwl Control Plane Commands");

        group.MapGet("/", async ([FromServices] ICommandInteractionService service, CancellationToken cancellationToken,
            [FromServices] IKnOwlAuthorizer? authorizer = null)
            => Results.Ok((await new KnOwlResourceVisibility(authorizer).FilterAsync(await service.GetAll(cancellationToken),
                KnOwlResourceKind.CommandDefinition, "knowl.commands.read", item => item.Id, cancellationToken)).Select(x => x.ToResponse())))
            .RequireKnOwlOperation(authorization, nameof(authorization.CommandsReadPolicy), "knowl.commands.read");

        group.MapGet("/{id:guid}", async (Guid id, [FromServices] ICommandInteractionService service, CancellationToken cancellationToken)
            => await service.GetById(id, includeVersions: true, cancellationToken) is { } item
                ? Results.Ok(item.ToResponse())
                : Results.NotFound())
            .RequireKnOwlOperation(authorization, nameof(authorization.CommandsReadPolicy), "knowl.commands.read");

        group.MapPost("/", async ([FromBody] CreateCommandRequest request, [FromServices] ICommandInteractionService service, CancellationToken cancellationToken) =>
        {
            var item = new CommandDefinition
            {
                Key = request.Key.Trim(),
                Name = request.Name.Trim(),
                Description = request.Description,
                Versions =
                {
                    new CommandVersion
                    {
                        VersionNumber = string.Empty,
                        PayloadSchemaJson = request.RequestDefinitionJson,
                        ReplyPayloadSchemaJson = NormalizeOptionalJson(request.ReplyDefinitionJson),
                        Comment = request.Comment
                    }
                }
            };

            await service.Create(item, cancellationToken);
            return Results.Created($"/api/v1/control-plane/commands/{item.Id}", item.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.CommandsWritePolicy), "knowl.commands.write");

        group.MapPut("/{id:guid}", async (Guid id, [FromBody] UpdateCommandRequest request, [FromServices] ICommandInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            await service.UpdateDefinition(id, request.Name.Trim(), request.Description, DateTime.UtcNow, cancellationToken);
            var updated = await service.GetById(id, includeVersions: true, cancellationToken);
            return Results.Ok(updated!.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.CommandsWritePolicy), "knowl.commands.write");

        group.MapPost("/{id:guid}/versions", async (Guid id, [FromBody] CreateCommandVersionRequest request, [FromServices] ICommandInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            var version = new CommandVersion
            {
                CommandDefinitionId = id,
                VersionNumber = string.Empty,
                PayloadSchemaJson = request.RequestDefinitionJson,
                ReplyPayloadSchemaJson = NormalizeOptionalJson(request.ReplyDefinitionJson),
                Comment = request.Comment
            };
            await service.AddVersion(id, version, cancellationToken);
            return Results.Created($"/api/v1/control-plane/commands/{id}/versions/{version.Id}", version.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.CommandsWritePolicy), "knowl.contract-versions.create");

        group.MapPost("/{id:guid}/versions/{versionId:guid}/transition", async (Guid id, Guid versionId, [FromBody] TransitionVersionRequest request, [FromServices] ICommandInteractionService commands, [FromServices] IContractVersionPromotionService promotion, CancellationToken cancellationToken) =>
        {
            var definition = await commands.GetById(id, includeVersions: true, cancellationToken);
            if (definition is null || definition.Versions.All(version => version.Id != versionId))
            {
                return Results.NotFound();
            }

            try { await promotion.TransitionCommandVersion(versionId, request.TargetStatus, cancellationToken); return Results.NoContent(); }
            catch (InvalidOperationException ex) { return Conflict(ex.Message); }
        }).RequireKnOwlTransition(authorization, nameof(authorization.CommandsWritePolicy));

        group.MapDelete("/{id:guid}", async (Guid id, [FromServices] ICommandInteractionService service, CancellationToken cancellationToken) =>
        {
            if (await service.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            await service.Delete(id, cancellationToken);
            return Results.NoContent();
        }).RequireKnOwlOperation(authorization, nameof(authorization.CommandsWritePolicy), "knowl.commands.write");
    }

    private static void MapArtifacts(RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/artifacts").WithTags("KnOwl Control Plane Artifacts");

        group.MapGet("/", async ([FromServices] IContractArtifactRepository repository, CancellationToken cancellationToken,
            [FromServices] IKnOwlAuthorizer? authorizer = null)
            => Results.Ok((await new KnOwlResourceVisibility(authorizer).FilterAsync(await repository.GetAll(cancellationToken),
                "knowl.artifacts.read", item => new KnOwlResourceKeyFactory().Create(item.ArtifactType, item.DefinitionId), cancellationToken)).Select(x => x.ToResponse())))
            .RequireKnOwlOperation(authorization, nameof(authorization.ArtifactsReadPolicy), "knowl.artifacts.read");

        group.MapGet("/deployed", async ([FromServices] IControlPlaneContractCatalogService catalog, CancellationToken cancellationToken,
            [FromServices] IKnOwlAuthorizer? authorizer = null)
            => Results.Ok((await new KnOwlResourceVisibility(authorizer).FilterAsync(await catalog.GetAll(cancellationToken),
                "knowl.artifacts.read", item => new KnOwlResourceKeyFactory().Create(item.ArtifactType, item.DefinitionId), cancellationToken)).Select(x => x.ToResponse())))
            .RequireKnOwlOperation(authorization, nameof(authorization.ArtifactsReadPolicy), "knowl.artifacts.read");

        group.MapPost("/events/{versionId:guid}/build", async (Guid versionId, [FromServices] IContractArtifactBuilder builder, CancellationToken cancellationToken) =>
        {
            try { var artifact = await builder.BuildEventArtifact(versionId, cancellationToken); return Results.Ok(new BuildArtifactResponse([artifact.ToResponse()])); }
            catch (InvalidOperationException ex) { return Conflict(ex.Message); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.ArtifactsBuildPolicy), "knowl.artifacts.build")
            .WithMetadata(new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.EventVersion, "versionId"));

        group.MapPost("/commands/{versionId:guid}/build", async (Guid versionId, [FromServices] IContractArtifactBuilder builder, CancellationToken cancellationToken) =>
        {
            try { var artifact = await builder.BuildCommandArtifact(versionId, cancellationToken); return Results.Ok(new BuildArtifactResponse([artifact.ToResponse()])); }
            catch (InvalidOperationException ex) { return Conflict(ex.Message); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.ArtifactsBuildPolicy), "knowl.artifacts.build")
            .WithMetadata(new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.CommandVersion, "versionId"));
    }

    private static void MapRuntimeEnvironments(RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/runtime-environments").WithTags("KnOwl Control Plane Runtime Environments");

        group.MapGet("/", async ([FromServices] IRuntimeEnvironmentRepository repository, CancellationToken cancellationToken)
            => Results.Ok((await repository.GetAll(cancellationToken)).Select(x => x.ToResponse())))
            .RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesReadPolicy), "knowl.runtime-nodes.read");

        group.MapGet("/{id:guid}", async (Guid id, [FromServices] IRuntimeEnvironmentRepository repository, CancellationToken cancellationToken)
            => await repository.GetById(id, cancellationToken) is { } item
                ? Results.Ok(item.ToResponse())
                : Results.NotFound())
            .RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesReadPolicy), "knowl.runtime-nodes.read");

        group.MapPost("/", async ([FromBody] CreateRuntimeEnvironmentRequest request, [FromServices] IRuntimeEnvironmentRepository repository, CancellationToken cancellationToken) =>
        {
            var item = new RuntimeEnvironment
            {
                Name = request.Name.Trim(),
                Code = request.Code.Trim(),
                Description = request.Description,
                IsEnabled = request.IsEnabled
            };
            await repository.Create(item, cancellationToken);
            return Results.Created($"/api/v1/control-plane/runtime-environments/{item.Id}", item.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesManagePolicy), "knowl.runtime-nodes.manage");

        group.MapPut("/{id:guid}", async (Guid id, [FromBody] UpdateRuntimeEnvironmentRequest request, [FromServices] IRuntimeEnvironmentRepository repository, CancellationToken cancellationToken) =>
        {
            var item = await repository.GetById(id, cancellationToken);
            if (item is null)
            {
                return Results.NotFound();
            }

            item.Name = request.Name.Trim();
            item.Code = request.Code.Trim();
            item.Description = request.Description;
            item.IsEnabled = request.IsEnabled;
            item.UpdatedAtUtc = DateTime.UtcNow;
            await repository.Update(item, cancellationToken);
            return Results.Ok(item.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesManagePolicy), "knowl.runtime-nodes.manage");
    }

    private static void MapRuntimeNodes(RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/runtime-nodes").WithTags("KnOwl Control Plane Runtime Nodes");

        group.MapGet("/", async ([FromServices] IRuntimeNodeRepository repository, CancellationToken cancellationToken)
            => Results.Ok((await repository.GetAll(cancellationToken)).Select(x => x.ToResponse())))
            .RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesReadPolicy), "knowl.runtime-nodes.read");

        group.MapGet("/{id:guid}", async (Guid id, [FromServices] IRuntimeNodeRepository repository, CancellationToken cancellationToken)
            => await repository.GetById(id, cancellationToken) is { } item
                ? Results.Ok(item.ToResponse())
                : Results.NotFound())
            .RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesReadPolicy), "knowl.runtime-nodes.read");

        group.MapPost("/", async ([FromBody] CreateRuntimeNodeRequest request, [FromServices] IRuntimeNodeRepository repository, CancellationToken cancellationToken) =>
        {
            if (await repository.GetByCode(request.Code.Trim(), cancellationToken) is not null)
            {
                return Conflict($"Runtime node code '{request.Code}' already exists.");
            }

            var item = new RuntimeNode
            {
                Name = request.Name.Trim(),
                Code = request.Code.Trim(),
                EnvironmentId = request.EnvironmentId,
                EnvironmentName = request.EnvironmentName.Trim(),
                DistributionMode = request.DistributionMode,
                EndpointBaseUri = request.EndpointBaseUri.Trim().TrimEnd('/'),
                EndpointApiPath = request.EndpointApiPath.Trim('/'),
                IsEnabled = request.IsEnabled,
                Description = request.Description,
                Status = RuntimeNodeStatus.Active
            };
            await repository.Create(item, cancellationToken);
            return Results.Created($"/api/v1/control-plane/runtime-nodes/{item.Id}", item.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesManagePolicy), "knowl.runtime-nodes.manage");

        group.MapPut("/{id:guid}", async (Guid id, [FromBody] UpdateRuntimeNodeRequest request, [FromServices] IRuntimeNodeRepository repository, CancellationToken cancellationToken) =>
        {
            var item = await repository.GetById(id, cancellationToken);
            if (item is null)
            {
                return Results.NotFound();
            }

            var duplicate = await repository.GetByCode(request.Code.Trim(), cancellationToken);
            if (duplicate is not null && duplicate.Id != id)
            {
                return Conflict($"Runtime node code '{request.Code}' already exists.");
            }

            item.Name = request.Name.Trim();
            item.Code = request.Code.Trim();
            item.EnvironmentId = request.EnvironmentId;
            item.EnvironmentName = request.EnvironmentName.Trim();
            item.DistributionMode = request.DistributionMode;
            item.EndpointBaseUri = request.EndpointBaseUri.Trim().TrimEnd('/');
            item.EndpointApiPath = request.EndpointApiPath.Trim('/');
            item.IsEnabled = request.IsEnabled;
            item.Description = request.Description;
            item.LastUpdatedAtUtc = DateTime.UtcNow;
            await repository.Update(item, cancellationToken);
            return Results.Ok(item.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesManagePolicy), "knowl.runtime-nodes.manage");

        group.MapDelete("/{id:guid}", async (Guid id, [FromServices] IRuntimeNodeRepository repository, CancellationToken cancellationToken) =>
        {
            if (await repository.GetById(id, cancellationToken) is null)
            {
                return Results.NotFound();
            }

            await repository.Delete(id, DateTime.UtcNow, cancellationToken);
            return Results.NoContent();
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesManagePolicy), "knowl.runtime-nodes.manage");

        group.MapPost("/{id:guid}/credentials/generate", async (Guid id, string issuerBaseUrl, [FromServices] IRuntimeNodeConnectionInteractionService service, [FromServices] IRuntimeNodeRepository repository, CancellationToken cancellationToken) =>
        {
            if (await repository.GetById(id, cancellationToken) is null)
            {
                return Results.NotFound();
            }

            var package = await service.GenerateCredentialPackage(id, issuerBaseUrl, cancellationToken);
            return Results.Ok(new CredentialPackageResponse(package.Json));
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeConnectionsManagePolicy), "knowl.runtime-connections.manage");

        group.MapPost("/{id:guid}/credentials/import", async (Guid id, [FromBody] ImportRuntimeNodeCredentialPackageRequest request, [FromServices] IRuntimeNodeConnectionInteractionService service, [FromServices] IRuntimeNodeRepository repository, CancellationToken cancellationToken) =>
        {
            if (await repository.GetById(id, cancellationToken) is null)
            {
                return Results.NotFound();
            }

            await service.ImportCredentialPackage(new ImportRuntimeNodeCredentialPackageInput
            {
                RuntimeNodeId = id,
                Package = request.CredentialPackageJson
            }, cancellationToken);
            return Results.NoContent();
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeConnectionsManagePolicy), "knowl.runtime-connections.manage");

        group.MapPost("/{id:guid}/connect/validate", async (Guid id, [FromServices] IRuntimeNodeConnectionInteractionService service, [FromServices] IRuntimeNodeRepository repository, CancellationToken cancellationToken) =>
        {
            if (await repository.GetById(id, cancellationToken) is null)
            {
                return Results.NotFound();
            }

            var result = await service.ValidateConnection(id, cancellationToken);
            return Results.Ok(new ConnectionValidationResponse(result.Succeeded, result.Message));
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeConnectionsManagePolicy), "knowl.runtime-connections.manage");
    }

    private static void MapReleases(RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/releases").WithTags("KnOwl Control Plane Releases");

        group.MapGet("/", async ([FromServices] IContractReleaseRepository repository, CancellationToken cancellationToken,
            [FromServices] IContractArtifactRepository? artifacts = null, [FromServices] IKnOwlAuthorizer? authorizer = null) =>
        {
            var visible = new List<ContractRelease>();
            var ownership = new KnOwlContractOwnership(artifacts, authorizer);
            foreach (var row in await repository.GetAll(cancellationToken))
            {
                var release = await repository.GetById(row.Id, includeItems: true, includeTargets: true, cancellationToken);
                if (release is not null && await ownership.IsVisibleAsync(release, cancellationToken)) visible.Add(release);
            }
            return Results.Ok(visible.Select(item => item.ToResponse()));
        })
            .RequireKnOwlOperation(authorization, nameof(authorization.ReleasesReadPolicy), "knowl.releases.read");

        group.MapGet("/{id:guid}", async (Guid id, [FromServices] IContractReleaseRepository repository, CancellationToken cancellationToken)
            => await repository.GetById(id, includeItems: true, includeTargets: true, cancellationToken) is { } item
                ? Results.Ok(item.ToResponse())
                : Results.NotFound())
            .RequireKnOwlOperation(authorization, nameof(authorization.ReleasesReadPolicy), "knowl.releases.read")
            .WithMetadata(new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.Release));

        group.MapPost("/", async ([FromBody] CreateReleaseRequest request, [FromServices] IContractReleaseInteractionService service, CancellationToken cancellationToken) =>
        {
            var release = await service.Create(request.Name.Trim(), request.Description, request.ArtifactIds, cancellationToken);
            return Results.Created($"/api/v1/control-plane/releases/{release.Id}", release.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.ReleasesCreatePolicy), "knowl.releases.create")
            .WithMetadata(new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.ArtifactSelection));

        group.MapPost("/{id:guid}/plan", async (Guid id, [FromBody] PlanReleaseRequest request, [FromServices] IContractReleaseInteractionService service, [FromServices] IContractReleaseRepository repository, CancellationToken cancellationToken) =>
        {
            if (await repository.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            var release = await service.Plan(id, request.RuntimeNodeIds, request.RolloutGroup, cancellationToken);
            return Results.Ok(release.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.ReleasesCreatePolicy), "knowl.releases.create")
            .WithMetadata(new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.Release));

        group.MapPost("/{id:guid}/execute", async (Guid id, [FromBody] ExecuteReleaseRequest request, [FromServices] IContractReleaseExecutionService execution, [FromServices] IContractReleaseRepository repository, CancellationToken cancellationToken) =>
        {
            if (await repository.GetById(id, cancellationToken: cancellationToken) is null)
            {
                return Results.NotFound();
            }

            var result = await execution.Execute(id, request.InitiatedBy, cancellationToken);
            var release = await repository.GetById(result.ReleaseId, includeItems: true, includeTargets: true, cancellationToken);
            return Results.Ok(new ContractReleaseExecutionResponse(release!.ToResponse(), result.Results.Select(x => x.ToResponse()).ToArray()));
        }).RequireKnOwlOperation(authorization, nameof(authorization.ReleasesExecutePolicy), "knowl.releases.execute")
            .WithMetadata(new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.Release));

        group.MapPost("/execute", async ([FromBody] CreateAndExecuteReleaseRequest request, [FromServices] IContractReleaseExecutionService execution, [FromServices] IContractReleaseRepository repository, CancellationToken cancellationToken) =>
        {
            var result = await execution.CreateAndExecute(
                request.Name.Trim(),
                request.Description,
                request.ArtifactIds,
                request.RuntimeNodeIds,
                request.RolloutGroup,
                request.InitiatedBy,
                cancellationToken);
            var release = await repository.GetById(result.ReleaseId, includeItems: true, includeTargets: true, cancellationToken);
            return Results.Ok(new ContractReleaseExecutionResponse(release!.ToResponse(), result.Results.Select(x => x.ToResponse()).ToArray()));
        }).RequireKnOwlOperation(authorization, nameof(authorization.ReleasesExecutePolicy), "knowl.releases.execute")
            .WithMetadata(new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.ArtifactSelection));
    }

    private static IResult Conflict(string detail)
        => Results.Problem(detail: detail, statusCode: StatusCodes.Status409Conflict);

    private static string? NormalizeOptionalJson(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;

    private static RouteHandlerBuilder RequireKnOwlPolicy(this RouteHandlerBuilder builder, string? policy)
        => string.IsNullOrWhiteSpace(policy) ? builder : builder.RequireAuthorization(policy);
}
