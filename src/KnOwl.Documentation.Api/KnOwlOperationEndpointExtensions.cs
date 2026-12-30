using KnOwl.Contracts.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace KnOwl.Documentation.Api;

/// <summary>Adds a canonical operation while preserving explicitly configured host policy requirements.</summary>
internal static class KnOwlOperationEndpointExtensions
{
    public static RouteHandlerBuilder RequireKnOwlOperation(this RouteHandlerBuilder endpoint,
        KnOwlApiAuthorizationOptions options, string propertyName, string permission)
    {
        endpoint.AddEndpointFilter<KnOwlDocumentationAuthorizationFilter>();
        endpoint.WithMetadata(new KnOwlOperationRequirement(permission));
        var hostPolicy = options.GetHostPolicy(propertyName);
        return string.IsNullOrWhiteSpace(hostPolicy) ? endpoint : endpoint.RequireAuthorization(hostPolicy);
    }
}
