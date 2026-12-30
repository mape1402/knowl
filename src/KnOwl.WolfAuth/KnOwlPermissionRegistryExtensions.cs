using global::WolfAuth;

namespace KnOwl.WolfAuth;

/// <summary>Registers KnOwl metadata through the reusable WolfAuth catalog without granting access.</summary>
public static class KnOwlPermissionRegistryExtensions
{
    /// <summary>Adds namespaced permissions and explicit role definitions; the host owns role assignment.</summary>
    public static WolfAuthPermissionRegistryBuilder AddKnOwlPermissions(this WolfAuthPermissionRegistryBuilder builder,
        KnOwlPermissionCatalog? catalog = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        catalog ??= new();
        foreach (var permission in catalog.Permissions) builder.AddPermission(permission);
        foreach (var role in catalog.Roles) builder.AddRole(role);
        return builder;
    }
}
