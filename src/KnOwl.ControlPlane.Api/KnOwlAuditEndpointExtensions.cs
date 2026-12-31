using System.Text.Json;
using KnOwl.Contracts.Auditing;
using KnOwl.Contracts.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace KnOwl.Auditing.Http;

/// <summary>Exposes the same bounded, permission-filtered evidence for query and portable JSON export.</summary>
internal static class KnOwlAuditEndpointExtensions
{
    internal static void MapKnOwlAudit(this RouteGroupBuilder endpoints)
    {
        endpoints.MapGet("/audit", Query).WithMetadata(new KnOwlOperationRequirement("knowl.audit.read"));
        endpoints.MapGet("/audit/export", Export).WithMetadata(new KnOwlOperationRequirement("knowl.audit.read"));
    }

    private static async Task<IResult> Query([FromServices] KnOwlAuditQueryService service, int? take, string? actorId,
        Guid? correlationId, string? resourceKey, bool? includeIdentity, CancellationToken cancellationToken)
    {
        try { return Results.Ok(await service.ReadAsync(new(take ?? 25, actorId, correlationId, resourceKey, includeIdentity ?? true), cancellationToken)); }
        catch (KnOwlAuthorizationException) { return Results.Problem(statusCode: 403, title: "Forbidden"); }
        catch (ArgumentException) { return Results.Problem(statusCode: 400, title: "Invalid audit query"); }
    }

    private static async Task<IResult> Export([FromServices] KnOwlAuditQueryService service, int? take, string? actorId,
        Guid? correlationId, string? resourceKey, bool? includeIdentity, CancellationToken cancellationToken)
    {
        try
        {
            var evidence = await service.ReadAsync(new(take ?? 25, actorId, correlationId, resourceKey, includeIdentity ?? true), cancellationToken);
            return Results.File(JsonSerializer.SerializeToUtf8Bytes(evidence, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                "application/json", "knowl-audit.json");
        }
        catch (KnOwlAuthorizationException) { return Results.Problem(statusCode: 403, title: "Forbidden"); }
        catch (ArgumentException) { return Results.Problem(statusCode: 400, title: "Invalid audit query"); }
    }
}
