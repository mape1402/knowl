using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Authorization;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Application;
using KnOwl.ControlPlane.Design.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace KnOwl.ControlPlane.Api;

/// <summary>Maps guarded review requests, catalog/history and independent decision/application actions.</summary>
public static class ContractReviewEndpointExtensions
{
    public static void MapKnOwlContractReviews(this RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/reviews").WithTags("KnOwl Contract Reviews")
            .AddEndpointFilter<KnOwlControlPlaneAuthorizationFilter>();
        ReadPolicy(group.MapGet("/", async ([AsParameters] ContractReviewQuery query,
            [FromServices] IContractReviewService service, CancellationToken cancellationToken, [FromServices] IKnOwlAuthorizer? authorizer = null)
            => Results.Ok(await new KnOwlOwnedReviewCatalog(service, authorizer).QueryAsync(query, cancellationToken))), authorization);
        ReadPolicy(group.MapGet("/{id:guid}", async (Guid id, [FromServices] IContractReviewService service, CancellationToken cancellationToken)
            => await service.Get(id, cancellationToken) is { } review ? Results.Ok(review) : Results.NotFound())
            .WithMetadata(new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.Review)), authorization);
        WritePolicy(group.MapPost("/{id:guid}/actions", async (Guid id, ActOnContractReview request,
            HttpContext context, [FromServices] IContractReviewService service, CancellationToken cancellationToken)
            => await Execute(() => service.Act(id, request.Revision, request.Action, Actor(context), request.Reason, cancellationToken, request.DeploymentVersion)))
            .WithMetadata(new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.Review)), authorization);
        var events = group.MapPost("/events/{versionId:guid}", async (Guid versionId, RequestContractReview request,
            HttpContext context, [FromServices] IContractReviewService service, CancellationToken cancellationToken)
            => await Execute(() => service.Request(ContractArtifactType.Event, versionId, request.Operation, Actor(context), cancellationToken)));
        events.WithMetadata(new KnOwlOperationRequirement("knowl.contract-versions.submit"),
            new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.EventVersion, "versionId"));
        Require(events, authorization.GetHostPolicy(authorization.ReviewsWritePolicy is not null
            ? nameof(authorization.ReviewsWritePolicy) : nameof(authorization.EventsWritePolicy)));
        var commands = group.MapPost("/commands/{versionId:guid}", async (Guid versionId, RequestContractReview request,
            HttpContext context, [FromServices] IContractReviewService service, CancellationToken cancellationToken)
            => await Execute(() => service.Request(ContractArtifactType.Command, versionId, request.Operation, Actor(context), cancellationToken)));
        commands.WithMetadata(new KnOwlOperationRequirement("knowl.contract-versions.submit"),
            new KnOwlOwnedReferenceRequirement(KnOwlOwnedReferenceKind.CommandVersion, "versionId"));
        Require(commands, authorization.GetHostPolicy(authorization.ReviewsWritePolicy is not null
            ? nameof(authorization.ReviewsWritePolicy) : nameof(authorization.CommandsWritePolicy)));
    }

    private static string Actor(HttpContext context) => context.User.Identity?.Name ?? "Unauthenticated API caller";
    private static async Task<IResult> Execute(Func<Task<ContractReview>> operation)
    {
        try { return Results.Ok(await operation()); }
        catch (KeyNotFoundException) { return Results.NotFound(); }
        catch (InvalidOperationException ex) { return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status409Conflict); }
    }
    private static void ReadPolicy(RouteHandlerBuilder endpoint, KnOwlApiAuthorizationOptions authorization)
    {
        endpoint.WithMetadata(new KnOwlOperationRequirement("knowl.reviews.read"));
        if (!string.IsNullOrWhiteSpace(authorization.ReviewsReadPolicy))
            Require(endpoint, authorization.GetHostPolicy(nameof(authorization.ReviewsReadPolicy)));
        else
        {
            Require(endpoint, authorization.GetHostPolicy(nameof(authorization.EventsReadPolicy)));
            Require(endpoint, authorization.GetHostPolicy(nameof(authorization.CommandsReadPolicy)));
        }
    }
    private static void WritePolicy(RouteHandlerBuilder endpoint, KnOwlApiAuthorizationOptions authorization)
    {
        endpoint.WithMetadata(new KnOwlOperationRequirement(arguments =>
        {
            var action = arguments.OfType<ActOnContractReview>().SingleOrDefault()?.Action?.Trim().ToLowerInvariant();
            return action switch
            {
                "approve" => "knowl.contract-versions.approve",
                "reject" => "knowl.contract-versions.reject",
                "apply" => "knowl.contract-versions.apply",
                "abort" => "knowl.contract-versions.submit",
                null or "" => null,
                _ => "knowl.contract-versions.review"
            };
        }).WithAuditAction(arguments => arguments.OfType<ActOnContractReview>().SingleOrDefault()?.Action?.Trim().ToLowerInvariant() switch
        {
            "approve" => "approve", "reject" => "reject", "apply" => "apply", "abort" => "abort", _ => null
        }));
        if (!string.IsNullOrWhiteSpace(authorization.ReviewsWritePolicy))
            Require(endpoint, authorization.GetHostPolicy(nameof(authorization.ReviewsWritePolicy)));
        else
        {
            Require(endpoint, authorization.GetHostPolicy(nameof(authorization.EventsWritePolicy)));
            Require(endpoint, authorization.GetHostPolicy(nameof(authorization.CommandsWritePolicy)));
        }
    }
    private static void Require(RouteHandlerBuilder endpoint, string? policy)
    {
        if (!string.IsNullOrWhiteSpace(policy)) endpoint.RequireAuthorization(policy);
    }
}

