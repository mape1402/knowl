using KnOwl.Auditing.Http;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Authorization;
using KnOwl.Contracts.Features;
using KnOwl.Runtime.Api.Contracts;
using KnOwl.Runtime.Api.Mapping;
using KnOwl.Runtime.Application.ArtifactDelivery;
using KnOwl.Runtime.Application.Catalog;
using KnOwl.Runtime.Application.Security;
using KnOwl.Runtime.Storage;
using KnOwl.Runtime.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace KnOwl.Runtime.Api;

/// <summary>
/// Maps the KnOwl Runtime REST API surface.
/// </summary>
public static class KnOwlRuntimeApiEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps Runtime REST endpoints under <c>/api/v1/runtime</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapKnOwlRuntimeApi(this IEndpointRouteBuilder endpoints, string? authorizationPolicy = null)
        => endpoints.MapKnOwlRuntimeApi(new KnOwlApiAuthorizationOptions { FallbackPolicy = authorizationPolicy }, null);

    /// <summary>
    /// Maps Runtime REST endpoints under <c>/api/v1/runtime</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapKnOwlRuntimeApi(this IEndpointRouteBuilder endpoints, KnOwlApiAuthorizationOptions? authorization)
        => endpoints.MapKnOwlRuntimeApi(authorization, null);

    /// <summary>
    /// Maps Runtime REST endpoints under <c>/api/v1/runtime</c>.
    /// </summary>
    public static IEndpointRouteBuilder MapKnOwlRuntimeApi(
        this IEndpointRouteBuilder endpoints,
        KnOwlApiAuthorizationOptions? authorization,
        KnOwlContractCatalogOptions? contractCatalog)
    {
        authorization ??= new KnOwlApiAuthorizationOptions();
        contractCatalog ??= new KnOwlContractCatalogOptions();
        var api = endpoints.MapGroup("/api/v1/runtime")
            .WithTags("KnOwl Runtime API");
        if (!string.IsNullOrWhiteSpace(authorization.FallbackPolicy))
        {
            api.RequireAuthorization(authorization.FallbackPolicy);
        }

        api.MapKnOwlAudit();

        api.MapGet("/status", () => Results.Ok(new RuntimeStatusResponse("KnOwl.Runtime", "ok")))
            .WithName("GetKnOwlRuntimeApiStatus");

        if (contractCatalog.Enabled)
        {
            MapArtifacts(api, authorization);
        }
        MapControlPlanes(api, authorization);

        return endpoints;
    }

    private static void MapArtifacts(RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/artifacts").WithTags("KnOwl Runtime Artifacts").AddEndpointFilter<KnOwlRuntimeAuthorizationFilter>();

        group.MapGet("/", async ([FromServices] IRuntimeContractCatalogService catalog, CancellationToken cancellationToken,
            [FromServices] IKnOwlAuthorizer? authorizer = null)
            => Results.Ok((await new KnOwlResourceVisibility(authorizer).FilterAsync(await catalog.GetAll(cancellationToken),
                "knowl.runtime-artifacts.read", item => new KnOwlResourceKeyFactory().Create(item.ArtifactType, item.DefinitionId), cancellationToken)).Select(x => x.ToResponse())))
            .RequireKnOwlOperation(authorization, nameof(authorization.RuntimeArtifactsReadPolicy), "knowl.runtime-artifacts.read");

        group.MapGet("/events/{eventKey}/versions/{versionNumber}", async (string eventKey, string versionNumber,
            [FromServices] IRuntimeContractCatalogService catalog, CancellationToken cancellationToken, [FromServices] IKnOwlAuthorizer? authorizer = null) =>
        {
            var artifact = await catalog.GetEvent(eventKey, versionNumber, cancellationToken);
            if (artifact is null) return Results.NotFound();
            return await CanReadArtifacts(authorizer, [artifact], cancellationToken)
                ? Results.Ok(artifact.ToResponse()) : Results.Problem(title: "Forbidden", statusCode: 403);
        })
            .RequireKnOwlOperation(authorization, nameof(authorization.RuntimeArtifactsReadPolicy), "knowl.runtime-artifacts.read");

        group.MapGet("/commands/{commandKey}/versions/{versionNumber}", async (string commandKey, string versionNumber,
            [FromServices] IRuntimeContractCatalogService catalog, CancellationToken cancellationToken, [FromServices] IKnOwlAuthorizer? authorizer = null) =>
        {
            var artifacts = await catalog.GetCommand(commandKey, versionNumber, cancellationToken);
            if (artifacts is not null && !await CanReadArtifacts(authorizer,
                    new[] { artifacts.RequestArtifact, artifacts.ReplyArtifact }.OfType<RuntimeContractArtifact>(), cancellationToken))
                return Results.Problem(title: "Forbidden", statusCode: 403);
            return artifacts is null
                ? Results.NotFound()
                : Results.Ok(new RuntimeCommandArtifactsResponse(
                    commandKey,
                    versionNumber,
                    artifacts.RequestArtifact.ToResponse(),
                    artifacts.ReplyArtifact?.ToResponse()));
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeArtifactsReadPolicy), "knowl.runtime-artifacts.read");
    }

    private static async ValueTask<bool> CanReadArtifacts(IKnOwlAuthorizer? authorizer,
        IEnumerable<RuntimeContractArtifact> artifacts, CancellationToken cancellationToken)
        => (await new KnOwlAuthorizationGuard(authorizer ?? new KnOwlDenyAuthorizer()).CheckAsync(
            artifacts.Select(artifact => new KnOwlOperationRequirement("knowl.runtime-artifacts.read")
                .WithResource(_ => new KnOwlResourceKeyFactory().Create(artifact.ArtifactType, artifact.DefinitionId))),
            [], cancellationToken)).IsAllowed;

    private static void MapControlPlanes(RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/control-planes").WithTags("KnOwl Runtime Control Planes").AddEndpointFilter<KnOwlRuntimeAuthorizationFilter>();

        group.MapGet("/", async ([FromServices] IRuntimeDesignNodeRepository repository, CancellationToken cancellationToken)
            => Results.Ok((await repository.GetAll(cancellationToken)).Select(x => x.ToResponse())))
            .RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesReadPolicy), "knowl.runtime-nodes.read");

        group.MapGet("/{id:guid}", async (Guid id, [FromServices] IRuntimeDesignNodeRepository repository, CancellationToken cancellationToken)
            => await repository.GetById(id, cancellationToken) is { } node
                ? Results.Ok(node.ToResponse())
                : Results.NotFound())
            .RequireKnOwlOperation(authorization, nameof(authorization.RuntimeNodesReadPolicy), "knowl.runtime-nodes.read");

        group.MapPost("/", async ([FromBody] UpsertRuntimeDesignNodeRequest request, [FromServices] IRuntimeDesignNodeConnectionService service, CancellationToken cancellationToken) =>
        {
            var node = await service.UpsertDesignNode(
                request.Id,
                request.Key.Trim(),
                request.Name.Trim(),
                request.DistributionMode,
                request.EndpointBaseUri.Trim().TrimEnd('/'),
                request.RemoteRuntimeNodeId.Trim(),
                request.IsEnabled,
                cancellationToken);

            return request.Id is null
                ? Results.Created($"/api/v1/runtime/control-planes/{node.Id}", node.ToResponse())
                : Results.Ok(node.ToResponse());
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeConnectionsManagePolicy), "knowl.runtime-connections.manage");

        group.MapPost("/{id:guid}/credentials/generate", async (Guid id, string issuerBaseUrl, [FromServices] IRuntimeDesignNodeRepository repository, [FromServices] IRuntimeDesignNodeConnectionService service, CancellationToken cancellationToken) =>
        {
            if (await repository.GetById(id, cancellationToken) is null)
            {
                return Results.NotFound();
            }

            var package = await service.GenerateCredentialPackage(id, issuerBaseUrl, cancellationToken);
            return Results.Ok(new RuntimeCredentialPackageResponse(package.Json));
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeConnectionsManagePolicy), "knowl.runtime-connections.manage");

        group.MapPost("/{id:guid}/credentials/import", async (Guid id, [FromBody] ImportRuntimeDesignNodeCredentialPackageRequest request, [FromServices] IRuntimeDesignNodeRepository repository, [FromServices] IRuntimeDesignNodeConnectionService service, CancellationToken cancellationToken) =>
        {
            if (await repository.GetById(id, cancellationToken) is null)
            {
                return Results.NotFound();
            }

            await service.ImportCredentialPackage(new ImportRuntimeDesignNodeCredentialPackageInput
            {
                DesignNodeId = id,
                Package = request.CredentialPackageJson
            }, cancellationToken);
            return Results.NoContent();
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeConnectionsManagePolicy), "knowl.runtime-connections.manage");

        group.MapPost("/{id:guid}/connect/validate", async (Guid id, [FromServices] IRuntimeDesignNodeRepository repository, [FromServices] IRuntimeDesignNodeConnectionService service, CancellationToken cancellationToken) =>
        {
            if (await repository.GetById(id, cancellationToken) is null)
            {
                return Results.NotFound();
            }

            var result = await service.ValidateConnection(id, cancellationToken);
            return Results.Ok(new RuntimeConnectionValidationResponse(result.Succeeded, result.Message));
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeConnectionsManagePolicy), "knowl.runtime-connections.manage");

        group.MapGet("/{sourceKey}/artifacts/pending", async (string sourceKey, [FromServices] IControlPlaneArtifactPullService pull, CancellationToken cancellationToken)
            => Results.Ok(await pull.GetPending(sourceKey, cancellationToken)))
            .RequireKnOwlOperation(authorization, nameof(authorization.RuntimeArtifactsReadPolicy), "knowl.runtime-artifacts.read");

        group.MapPost("/{sourceKey}/artifacts/{releaseTargetId:guid}/apply", async (string sourceKey, Guid releaseTargetId, [FromServices] IControlPlaneArtifactPullService pull, CancellationToken cancellationToken) =>
        {
            var result = await pull.Apply(sourceKey, releaseTargetId, cancellationToken);
            return Results.Ok(new ApplyArtifactResponse(
                releaseTargetId,
                result.Accepted,
                result.Status,
                result.Message));
        }).RequireKnOwlOperation(authorization, nameof(authorization.RuntimeArtifactsApplyPolicy), "knowl.runtime-artifacts.apply");
    }

    private static RouteHandlerBuilder RequireKnOwlPolicy(this RouteHandlerBuilder builder, string? policy)
        => string.IsNullOrWhiteSpace(policy) ? builder : builder.RequireAuthorization(policy);
}
