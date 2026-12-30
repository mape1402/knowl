using KnOwl.Contracts.Authorization;
using Microsoft.AspNetCore.Builder;
using KnOwl.ControlPlane.Api.Contracts;
using KnOwl.ControlPlane.Design.Core;

namespace KnOwl.ControlPlane.Api;

/// <summary>Adds a canonical operation while preserving explicitly configured host policy requirements.</summary>
internal static class KnOwlOperationEndpointExtensions
{
    public static RouteHandlerBuilder RequireKnOwlOperation(this RouteHandlerBuilder endpoint,
        KnOwlApiAuthorizationOptions options, string propertyName, string permission)
    {
        endpoint.WithMetadata(new KnOwlOperationRequirement(permission));
        var hostPolicy = options.GetHostPolicy(propertyName);
        return string.IsNullOrWhiteSpace(hostPolicy) ? endpoint : endpoint.RequireAuthorization(hostPolicy);
    }

    public static RouteHandlerBuilder RequireKnOwlTransition(this RouteHandlerBuilder endpoint,
        KnOwlApiAuthorizationOptions options, string propertyName)
    {
        endpoint.WithMetadata(new KnOwlOperationRequirement(arguments =>
            arguments.OfType<TransitionVersionRequest>().SingleOrDefault()?.TargetStatus switch
            {
                ContractVersionStatus.Draft => "knowl.contract-versions.reject",
                ContractVersionStatus.InReview => "knowl.contract-versions.submit",
                ContractVersionStatus.Abandoned => "knowl.contract-versions.edit",
                ContractVersionStatus.Approved => "knowl.contract-versions.approve",
                ContractVersionStatus.Deployed => "knowl.contract-versions.distribute",
                ContractVersionStatus.Deprecated or ContractVersionStatus.Archived => "knowl.contract-versions.promote",
                _ => null
            }));
        var hostPolicy = options.GetHostPolicy(propertyName);
        return string.IsNullOrWhiteSpace(hostPolicy) ? endpoint : endpoint.RequireAuthorization(hostPolicy);
    }
}
