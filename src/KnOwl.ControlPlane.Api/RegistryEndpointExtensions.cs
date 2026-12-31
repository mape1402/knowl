using Microsoft.AspNetCore.Authorization;
using KnOwl.Contracts.Artifacts;
using KnOwl.Contracts.Authorization;
using KnOwl.Contracts.Registry;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Registry;
using KnOwl.Documentation.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace KnOwl.ControlPlane.Api;

internal static class RegistryEndpointExtensions
{
    private static bool IsExactValue(string? value, int maximum)
        => !string.IsNullOrWhiteSpace(value) && value.Length <= maximum && value == value.Trim();

    private static RouteHandlerBuilder RequireKnOwlPolicy(this RouteHandlerBuilder builder, string? policy)
        => string.IsNullOrWhiteSpace(policy) ? builder : builder.RequireAuthorization(policy);

    internal static void MapKnOwlRegistry(this RouteGroupBuilder api, KnOwlApiAuthorizationOptions authorization)
    {
        var group = api.MapGroup("/registry").WithTags("KnOwl Backend Registry");

        group.MapPost("/map/documentation", async ([FromBody] LinkBackendMapDocumentationRequest request,
            [FromServices] IBackendMapDocumentationRegistry registry, [FromServices] IServiceProvider services,
            CancellationToken cancellationToken) =>
        {
            var versionId = request.DocumentationPageVersionId;
            if (request.Query is null || versionId == Guid.Empty) return Results.BadRequest();
            var documents = services.GetService<IDocumentationRepository>();
            if (documents is null) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            if (await ResolveDocument(documents, versionId, cancellationToken) is null) return Results.NotFound();
            try { await registry.Link(request.Query, versionId, cancellationToken); return Results.NoContent(); }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write").RequireKnOwlOperation(authorization, nameof(authorization.DocumentationReadPolicy), "knowl.documentation.read");

        group.MapPost("/map/orchestrations", async ([FromBody] RegisterBackendMapOrchestrationRequest request,
            [FromServices] IBackendMapOrchestrationRegistry registry, CancellationToken cancellationToken) =>
        {
            try
            {
                var created = await registry.Register(request.Key, request.VersionNumber, request.OwnerTeam, cancellationToken);
                return Results.Created($"/api/v1/control-plane/registry/map/orchestration/{Uri.EscapeDataString(created.Key)}/versions/{Uri.EscapeDataString(created.VersionNumber)}?ownerTeam={Uri.EscapeDataString(created.OwnerTeam)}", created);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapPost("/map/orchestrations/{parentId:guid}/children", async (Guid parentId,
            [FromBody] LinkBackendMapChildRequest request, [FromServices] IBackendMapOrchestrationRegistry registry, CancellationToken cancellationToken) =>
        {
            try { await registry.LinkChild(parentId, request.ChildId, cancellationToken); return Results.NoContent(); }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapPost("/map/reconcile", async ([FromBody] ReconcileRuntimeLineageRequest request,
            [FromServices] IBackendMapGraph graph, CancellationToken cancellationToken) =>
        {
            if (request.Query is null || request.Observations is null) return Results.BadRequest();
            try
            {
                var designed = await graph.Query(request.Query, cancellationToken);
                return designed is null ? Results.NotFound() : Results.Ok(RuntimeLineageReconciler.Compare(designed, request.Observations));
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapGet("/map/{kind}/{key}/versions/{versionNumber}", async (string kind, string key, string versionNumber,
            string? ownerTeam, HttpContext context, [FromServices] IBackendMapGraph graph, CancellationToken cancellationToken) =>
        {
            var nodeKind = kind switch
            {
                "service" => BackendMapNodeKind.Service,
                "event" => BackendMapNodeKind.Event,
                "command" => BackendMapNodeKind.Command,
                "api" => BackendMapNodeKind.Api,
                "capability" => BackendMapNodeKind.Capability,
                "orchestration" => BackendMapNodeKind.Orchestration,
                _ => (BackendMapNodeKind?)null
            };
            if (nodeKind is null || !IsExactValue(key, 100) || !IsExactValue(versionNumber, 64) || !IsExactValue(ownerTeam, 100))
                return Results.BadRequest();
            try
            {
                var result = await graph.Query(new(nodeKind.Value, key, versionNumber, ownerTeam!), cancellationToken);
                if (result is null) return Results.NotFound();
                return Results.Ok(await ResolveReferences(result, context, authorization.DocumentationReadPolicy, cancellationToken));
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapGet("/lineage/{kind}/{versionId:guid}", async (string kind, Guid versionId,
            [FromServices] IVersionLineageRegistry registry, CancellationToken cancellationToken) =>
        {
            try { return Results.Ok(await registry.GetLineage(new(kind, versionId), cancellationToken)); }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapGet("/impact/{kind}/{versionId:guid}", async (string kind, Guid versionId,
            [FromServices] IVersionLineageRegistry registry, CancellationToken cancellationToken) =>
        {
            try { return Results.Ok(await registry.GetImpact(new(kind, versionId), cancellationToken)); }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapPost("/lineage/{kind}/{versionId:guid}/deprecate", async (string kind, Guid versionId,
            [FromBody] DeprecateVersionRequest request, [FromServices] IVersionLineageRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            try { await registry.Deprecate(new(kind, versionId), request.Replacement, cancellationToken); return Results.NoContent(); }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapPost("/dependencies", async ([FromBody] RegisterVersionDependencyRequest request,
            [FromServices] IVersionLineageRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            try { await registry.AddDependency(request.Dependent, request.Target, cancellationToken); return Results.NoContent(); }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapGet("/services/{serviceId:guid}/messaging", async (
            Guid serviceId, [FromServices] IMessagingInventoryRegistry registry, CancellationToken cancellationToken) =>
        {
            try
            {
                var entries = await registry.ListMessaging(serviceId, cancellationToken);
                return entries is null ? Results.NotFound() : Results.Ok(entries);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapGet("/services/{serviceId:guid}/messaging/{key}/versions/{versionNumber}", async (
            Guid serviceId, string key, string versionNumber, [FromServices] IMessagingInventoryRegistry registry, CancellationToken cancellationToken) =>
        {
            try
            {
                var entry = await registry.GetMessaging(serviceId, key, versionNumber, cancellationToken);
                return entry is null ? Results.NotFound() : Results.Ok(entry);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapPost("/services/{serviceId:guid}/messaging", async (
            Guid serviceId, [FromBody] RegisterMessagingRequest request,
            [FromServices] IMessagingInventoryRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            var type = ParseContractType(request.ContractType ?? string.Empty);
            if (type is null) return Results.BadRequest();
            try
            {
                var entry = await registry.RegisterMessaging(new MessagingRegistration(Guid.Empty, serviceId, request.Key, request.VersionNumber,
                    request.Role, request.ChannelKind, request.ChannelName, type.Value, request.ContractKey, request.ContractVersion, request.DeliverySemantics), cancellationToken);
                return Results.Created($"/api/v1/control-plane/registry/services/{serviceId}/messaging/{Uri.EscapeDataString(entry.Key)}/versions/{Uri.EscapeDataString(entry.VersionNumber)}", entry);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapPost("/services/{serviceId:guid}/operations/import-openapi", async (
            Guid serviceId, [FromBody] ImportOpenApiRequest request,
            [FromServices] IApiOperationRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            try
            {
                var operations = await registry.ImportOpenApi(serviceId, request.Document, request.ContractBindings, cancellationToken);
                return Results.Ok(operations);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapGet("/services/{serviceId:guid}/operations", async (
            Guid serviceId, [FromServices] IApiOperationRegistry registry, CancellationToken cancellationToken) =>
        {
            try
            {
                var operations = await registry.ListOperations(serviceId, cancellationToken);
                return operations is null ? Results.NotFound() : Results.Ok(operations);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapGet("/services/{serviceId:guid}/operations/{operationKey}/versions/{versionNumber}", async (
            Guid serviceId, string operationKey, string versionNumber, [FromServices] IApiOperationRegistry registry, CancellationToken cancellationToken) =>
        {
            try
            {
                var operation = await registry.GetOperation(serviceId, operationKey, versionNumber, cancellationToken);
                return operation is null ? Results.NotFound() : Results.Ok(operation);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapPost("/services/{serviceId:guid}/operations", async (
            Guid serviceId, [FromBody] RegisterApiOperationRequest request,
            [FromServices] IApiOperationRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            try
            {
                var value = await registry.RegisterOperation(new ApiOperationRegistration(Guid.Empty, serviceId, request.Key, request.VersionNumber, request.Transport,
                    request.HttpMethod, request.HttpPath, request.Rpc, request.RequestContract, request.ResponseContract, request.AuthenticationRequirements), cancellationToken);
                return Results.Created($"/api/v1/control-plane/registry/services/{serviceId}/operations/{Uri.EscapeDataString(value.Key)}/versions/{Uri.EscapeDataString(value.VersionNumber)}", value);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapGet("/contracts/{contractType}/{contractKey}/versions/{versionNumber}/flow", async (
            string contractType, string contractKey, string versionNumber, [FromServices] IContractFlowRegistry registry, CancellationToken cancellationToken) =>
        {
            var type = ParseContractType(contractType);
            if (type is null) return Results.BadRequest();
            try
            {
                var flow = await registry.GetContractFlow(type.Value, contractKey, versionNumber, cancellationToken);
                return flow is null ? Results.NotFound() : Results.Ok(flow);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapPost("/contracts/{contractType}/{contractKey}/versions/{versionNumber}/producer", async (
            string contractType, string contractKey, string versionNumber, [FromBody] ContractFlowServiceRequest request,
            [FromServices] IContractFlowRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            var type = ParseContractType(contractType);
            if (type is null) return Results.BadRequest();
            try { await registry.SetProducer(type.Value, contractKey, versionNumber, request.ServiceId, cancellationToken); return Results.NoContent(); }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapPost("/contracts/{contractType}/{contractKey}/versions/{versionNumber}/consumer-services", async (
            string contractType, string contractKey, string versionNumber, [FromBody] ContractFlowServiceRequest request,
            [FromServices] IContractFlowRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            var type = ParseContractType(contractType);
            if (type is null) return Results.BadRequest();
            try { await registry.AddServiceConsumer(type.Value, contractKey, versionNumber, request.ServiceId, cancellationToken); return Results.NoContent(); }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapPost("/contracts/{contractType}/{contractKey}/versions/{versionNumber}/consumer-orchestrations", async (
            string contractType, string contractKey, string versionNumber, [FromBody] ContractFlowOrchestrationRequest request,
            [FromServices] IContractFlowRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            var type = ParseContractType(contractType);
            if (type is null) return Results.BadRequest();
            try { await registry.AddOrchestrationConsumer(type.Value, contractKey, versionNumber, request.Key, request.VersionNumber, cancellationToken); return Results.NoContent(); }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapGet("/contexts/{contextKey}/versions/{versionNumber}", async (
            string contextKey, string versionNumber, [FromServices] IBoundedContextRegistry registry, CancellationToken cancellationToken) =>
        {
            if (!IsExactValue(contextKey, 100) || !IsExactValue(versionNumber, 64)) return Results.BadRequest();
            var context = await registry.GetBoundedContext(contextKey, versionNumber, cancellationToken);
            return context is null ? Results.NotFound() : Results.Ok(context);
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapGet("/contexts/{contextId:guid}/services/{serviceKey}/versions/{versionNumber}", async (
            Guid contextId, string serviceKey, string versionNumber, [FromServices] IBoundedContextRegistry registry, CancellationToken cancellationToken) =>
        {
            if (contextId == Guid.Empty || !IsExactValue(serviceKey, 100) || !IsExactValue(versionNumber, 64)) return Results.BadRequest();
            var service = await registry.GetService(contextId, serviceKey, versionNumber, cancellationToken);
            return service is null ? Results.NotFound() : Results.Ok(service);
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapGet("/contracts/{contractType}/{contractKey}/versions/{versionNumber}/owner", async (
            string contractType, string contractKey, string versionNumber, [FromServices] IBoundedContextRegistry registry, CancellationToken cancellationToken) =>
        {
            if (!IsExactValue(contractKey, 100) || !IsExactValue(versionNumber, 13)) return Results.BadRequest();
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
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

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
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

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
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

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
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapGet("/capabilities/{capabilityKey}/versions/{versionNumber}", async (
            string capabilityKey, string versionNumber, [FromServices] ICapabilityRegistry registry, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(capabilityKey) || capabilityKey.Length > 100 || string.IsNullOrWhiteSpace(versionNumber) || versionNumber.Length > 64) return Results.BadRequest();
            try
            {
                var capability = await registry.GetCapability(capabilityKey, versionNumber, cancellationToken);
                return capability is null ? Results.NotFound() : Results.Ok(capability);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryReadPolicy), "knowl.registry.read");

        group.MapPost("/capabilities", async ([FromBody] RegisterCapabilityRequest request,
            [FromServices] ICapabilityRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            try
            {
                var capability = await registry.RegisterCapability(request.Key, request.VersionNumber, request.OwnerTeam, request.Maturity, cancellationToken);
                return Results.Created($"/api/v1/control-plane/registry/capabilities/{Uri.EscapeDataString(capability.Key)}/versions/{Uri.EscapeDataString(capability.VersionNumber)}", capability);
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");

        group.MapPost("/capabilities/{capabilityId:guid}/providers", async (Guid capabilityId, [FromBody] AddCapabilityProviderRequest request,
            [FromServices] ICapabilityRegistryRepository registry, CancellationToken cancellationToken) =>
        {
            try
            {
                await registry.AddProvider(capabilityId, request.ServiceId, cancellationToken);
                return Results.NoContent();
            }
            catch (ArgumentException) { return Results.BadRequest(); }
            catch (InvalidOperationException) { return Results.Conflict(); }
        }).RequireKnOwlOperation(authorization, nameof(authorization.RegistryWritePolicy), "knowl.registry.write");
    }

    private static async Task<BackendMapDocumentationReference?> ResolveDocument(
        IDocumentationRepository documents, Guid versionId, CancellationToken token)
    {
        var version = await documents.GetVersion(versionId, cancellationToken: token);
        if (version is null) return null;
        var page = await documents.GetPage(version.PageId, cancellationToken: token);
        if (page is null) return null;
        var topic = await documents.GetTopic(page.TopicId, token);
        if (topic is null) return null;
        var space = await documents.GetSpace(topic.SpaceId, token);
        return space is null ? null : new(space.Id, topic.Id, page.Id, version.Id, page.Title, version.VersionNumber);
    }

    private static async Task<BackendMapGraph> ResolveReferences(BackendMapGraph graph, HttpContext context,
        string? policy, CancellationToken token)
    {
        var ids = graph.Nodes.SelectMany(node => node.DocumentationVersionIds).Distinct().ToArray();
        if (ids.Length == 0) return graph;
        var services = context.RequestServices;
        var allowed = string.IsNullOrWhiteSpace(policy) ||
            (await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(context.User, context, policy)).Succeeded;
        var documents = allowed ? services.GetService<IDocumentationRepository>() : null;
        var references = new Dictionary<Guid, BackendMapDocumentationReference?>();
        foreach (var id in ids)
            references[id] = documents is null ? null : await ResolveDocument(documents, id, token);
        var nodes = graph.Nodes.Select(node => node with
        {
            Documentation = node.DocumentationVersionIds.Select(id => references[id]).ToArray()
        }).ToArray();
        return graph with { Root = nodes.Single(node => node.Id == graph.Root.Id), Nodes = nodes };
    }

    private static ContractArtifactType? ParseContractType(string type)
        => type.Equals("event", StringComparison.OrdinalIgnoreCase) ? ContractArtifactType.Event :
           type.Equals("command", StringComparison.OrdinalIgnoreCase) ? ContractArtifactType.Command : null;
}
