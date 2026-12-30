using KnOwl.Contracts.Authorization;
using KnOwl.WebUI.Shell;
using KnOwl.WolfAuth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace KnOwl.Tests;

/// <summary>Explicitly supplies an authorized actor to business fixtures that are independent of authorization policy.</summary>
internal static class KnOwlFixtureAuthorizationExtensions
{
    /// <summary>Allows registered permissions for this test host while preserving any explicitly installed authorizer.</summary>
    internal static IServiceCollection AddKnOwlFixtureAuthorization(this IServiceCollection services)
    {
        services.TryAddScoped<IKnOwlAuthorizer>(_ => new FixtureAuthorizer());
        services.TryAddScoped<KnOwlActionVisibility>();
        return services;
    }

    /// <summary>Supplies explicit all-resource access to trusted business-only page-model fixtures.</summary>
    internal static KnOwlResourceVisibility CreateVisibility() => new(new FixtureAuthorizer());

    private sealed class FixtureAuthorizer : IKnOwlAuthorizer
    {
        private readonly HashSet<string> _permissions = new KnOwlPermissionCatalog().Permissions
            .Select(permission => permission.Key.Value).ToHashSet(StringComparer.Ordinal);

        public ValueTask<KnOwlAuthorizationDecision> AuthorizeAsync(KnOwlAuthorizationRequest request, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(new KnOwlAuthorizationDecision { IsAllowed = _permissions.Contains(request.PermissionKey),
                Reason = "explicit-business-fixture", ActorId = "fixture-actor", PolicyVersion = "fixture-v1" });
        }
    }
}
