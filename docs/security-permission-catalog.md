# KnOwl permission catalog

`KnOwl.WolfAuth` registers KnOwl definitions through `WolfAuthPermissionRegistryBuilder.AddKnOwlPermissions()`. This optional integration references the reusable WolfAuth contracts. KnOwl.Contracts retains no WolfAuth implementation dependency. Registration adds metadata and roles; it assigns no subject, group or role automatically.

Keys use the `knowl.` namespace. The catalog covers portal, schema types, metadata, events, commands, contract definitions/versions, reviews, artifacts, registry, releases, runtime nodes/connections/artifacts, documentation and security administration. Each permission carries WolfAuth's positive `Version` and `IsDeprecated` metadata. A `KnOwlPermissionCatalog` can replace metadata for an existing stable key; invalid versions, risks, unknown keys and duplicate replacements fail configuration explicitly. Hosts manage assignments and policy activation through WolfAuth rather than changing keys or duplicating its core types.

| Role | Explicit default permissions |
| --- | --- |
| `knowl.viewer` | Read/catalog/download actions |
| `knowl.contributor` | Viewer actions plus content writes, version create/edit/submit and artifact build |
| `knowl.reviewer` | Viewer actions plus review/approve/reject/apply |
| `knowl.operator` | Viewer actions plus promotion, release/distribution, runtime management and documentation publication |
| `knowl.administrator` | Every explicitly listed KnOwl permission, including security override and ownership transfer |

Roles have explicit permission arrays, with no wildcard or implicit role inheritance. Hosts can assign multiple roles when one person needs both editing and review functions. The KnOwl administrator is namespaced; catalog installation does not grant the global WolfAuth administrator role.

`KnOwlWolfAuthPolicyMapper`, constructed with the host's `IWolfAuthPolicyNameCodec`, maps missing coarse `KnOwlApiAuthorizationOptions` to catalog permission policies. It fills null values only and retains custom policy names, the configured fallback and explicitly empty values. Endpoint and resource authorization remain authoritative; hiding an action in a host UI does not authorize it. Catalog definitions alone do not replace those enforcement layers.

The development dependency is immutable private WolfAuth `0.0.0-build.52690514271.1`, source `3f4bb523c230be1f84b6263f72cd77e42cd61a96`. The host may override `WolfAuthVersion` for an explicitly qualified matching dependency set. Stable public promotion requires its normal accepted source/dependency qualification; a private build is not a public release.
