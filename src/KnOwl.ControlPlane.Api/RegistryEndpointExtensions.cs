using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Authorization;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Registry;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace KnOwl.ControlPlane.Api;

internal static class RegistryEndpointExtensions
{
    private static RouteHandlerBuilder RequireKnOwlPolicy(this RouteHandlerBuilder builder, string? policy)
        => string.IsNullOrWhiteSpace(policy) ? builder : builder.RequireAuthorization(policy);

    internal static void MapKnOwlRegistry(this RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/registry").WithTags("KnOwl Backend Registry");

        group.MapGet("/contexts/{contextKey}/versions/{versionNumber}", async (
            string contextKey, string versionNumber, [FromServices] IBoundedContextRegistry registry, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(contextKey) || contextKey.Length > 100 || string.IsNullOrWhiteSpace(versionNumber) || versionNumber.Length > 64) return Results.BadRequest();
            var context = await registry.GetBoundedContext(contextKey, versionNumber, cancellationToken);
            return context is null ? Results.NotFound() : Results.Ok(context);
        }).RequireKnOwlPolicy(authorization.RegistryReadPolicy);

        group.MapGet("/contexts/{contextId:guid}/services/{serviceKey}/versions/{versionNumber}", async (
            Guid contextId, string serviceKey, string versionNumber, [FromServices] IBoundedContextRegistry registry, CancellationToken cancellationToken) =>
        {
            if (contextId == Guid.Empty || string.IsNullOrWhiteSpace(serviceKey) || serviceKey.Length > 100 || string.IsNullOrWhiteSpace(versionNumber) || versionNumber.Length > 64) return Results.BadRequest();
            var service = await registry.GetService(contextId, serviceKey, versionNumber, cancellationToken);
            return service is null ? Results.NotFound() : Results.Ok(service);
        }).RequireKnOwlPolicy(authorization.RegistryReadPolicy);

        group.MapGet("/contracts/{contractType}/{contractKey}/versions/{versionNumber}/owner", async (
            string contractType, string contractKey, string versionNumber, [FromServices] IBoundedContextRegistry registry, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(contractKey) || contractKey.Length > 100 || string.IsNullOrWhiteSpace(versionNumber) || versionNumber.Length > 13) return Results.BadRequest();
            var type = contractType.Equals("event", StringComparison.OrdinalIgnoreCase) ? ContractArtifactType.Event :
                contractType.Equals("command", StringComparison.OrdinalIgnoreCase) ? ContractArtifactType.Command : (ContractArtifactType?)null;
            if (type is null) return Results.BadRequest();
            try
            {
                var owner = await registry.GetContractOwner(type.Value, contractKey, versionNumber, cancellationToken);
                return owner is null ? Results.NotFound() : Results.Ok(owner);
            }
            catch (InvalidOperationException)
            {
                return Results.Conflict();
            }
        }).RequireKnOwlPolicy(authorization.RegistryReadPolicy);

        group.MapPost("/contexts", async ([FromBody] RegisterContextRequest request,
            [FromServices] IBoundedContextRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            try
            {
                var context = await registry.RegisterBoundedContext(request.Key, request.VersionNumber, request.OwnerTeam, request.Lifecycle, cancellationToken);
                return Results.Created($"/api/v1/control-plane/registry/contexts/{Uri.EscapeDataString(context.Key)}/versions/{Uri.EscapeDataString(context.VersionNumber)}", context);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlPolicy(authorization.RegistryWritePolicy);

        group.MapPost("/contexts/{contextId:guid}/services", async (Guid contextId, [FromBody] RegisterServiceRequest request,
            [FromServices] IBoundedContextRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            if (contextId == Guid.Empty) return Results.BadRequest();
            try
            {
                var service = await registry.RegisterService(contextId, request.Key, request.VersionNumber, request.OwnerTeam, request.Lifecycle, request.EnvironmentIds, cancellationToken);
                return Results.Created($"/api/v1/control-plane/registry/contexts/{contextId}/services/{Uri.EscapeDataString(service.Key)}/versions/{Uri.EscapeDataString(service.VersionNumber)}", service);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlPolicy(authorization.RegistryWritePolicy);

        group.MapPost("/contracts/{contractType}/{contractKey}/versions/{versionNumber}/owner", async (
            string contractType, string contractKey, string versionNumber, [FromBody] AssignContractOwnerRequest request,
            [FromServices] IBoundedContextRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            var type = contractType.Equals("event", StringComparison.OrdinalIgnoreCase) ? ContractArtifactType.Event :
                contractType.Equals("command", StringComparison.OrdinalIgnoreCase) ? ContractArtifactType.Command : (ContractArtifactType?)null;
            if (type is null || request.BoundedContextId == Guid.Empty || request.ServiceId == Guid.Empty) return Results.BadRequest();
            try
            {
                await registry.AssignContractOwner(type.Value, contractKey, versionNumber, request.BoundedContextId, request.ServiceId, cancellationToken);
                return Results.NoContent();
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlPolicy(authorization.RegistryWritePolicy);
    }
}
