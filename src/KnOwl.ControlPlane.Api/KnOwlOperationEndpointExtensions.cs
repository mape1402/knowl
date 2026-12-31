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
        endpoint.WithMetadata(BindResource(new KnOwlOperationRequirement(permission), propertyName));
        var hostPolicy = options.GetHostPolicy(propertyName);
        return string.IsNullOrWhiteSpace(hostPolicy) ? endpoint : endpoint.RequireAuthorization(hostPolicy);
    }

    public static RouteHandlerBuilder RequireKnOwlTransition(this RouteHandlerBuilder endpoint,
        KnOwlApiAuthorizationOptions options, string propertyName)
    {
        endpoint.WithMetadata(BindResource(new KnOwlOperationRequirement(arguments =>
            arguments.OfType<TransitionVersionRequest>().SingleOrDefault()?.TargetStatus switch
            {
                ContractVersionStatus.Draft => "knowl.contract-versions.reject",
                ContractVersionStatus.InReview => "knowl.contract-versions.submit",
                ContractVersionStatus.Abandoned => "knowl.contract-versions.edit",
                ContractVersionStatus.Approved => "knowl.contract-versions.approve",
                ContractVersionStatus.Deployed => "knowl.contract-versions.distribute",
                ContractVersionStatus.Deprecated or ContractVersionStatus.Archived => "knowl.contract-versions.promote",
                _ => null
            }), propertyName));
        var hostPolicy = options.GetHostPolicy(propertyName);
        return string.IsNullOrWhiteSpace(hostPolicy) ? endpoint : endpoint.RequireAuthorization(hostPolicy);
    }

    private static KnOwlOperationRequirement BindResource(KnOwlOperationRequirement requirement, string propertyName)
    {
        KnOwlResourceKind? kind = propertyName.StartsWith("Events", StringComparison.Ordinal) ? KnOwlResourceKind.EventDefinition :
            propertyName.StartsWith("Commands", StringComparison.Ordinal) ? KnOwlResourceKind.CommandDefinition :
            propertyName.StartsWith("SchemaTypes", StringComparison.Ordinal) ? KnOwlResourceKind.SchemaType :
            propertyName.StartsWith("Metadata", StringComparison.Ordinal) ? KnOwlResourceKind.MetadataField : null;
        if (kind is null) return requirement;
        return requirement.WithResource(arguments =>
        {
            var rootId = arguments.OfType<Guid>().Select(id => (Guid?)id).FirstOrDefault();
            return rootId is null ? null : new KnOwlResourceKeyFactory().Create(kind.Value, rootId.Value);
        });
    }
}
