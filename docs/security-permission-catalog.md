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

## Authoritative API authorization

`IKnOwlAuthorizer` in `KnOwl.Contracts` is the optional authorization boundary. Requests contain a server-defined permission and optional resource key; the caller cannot supply an actor or effective grants. Register a host implementation for custom authorization, or call `AddKnOwlWolfAuthAuthorization()` after configuring WolfAuth, its current-subject accessor, KnOwl permission registry, policy version, audit store and unit of work. The same adapter uses the Local or Remote `IWolfAuthEvaluator` supplied by that composition. Authentication configuration and assignments remain host-owned.

Control Plane, Runtime data/administration and Documentation routes check their canonical operation before calling an application service. Review submit/approve/reject/apply are separate operations. Lifecycle transition permissions follow the requested target; the existing business transition policy still decides whether that transition is legal. Importing a documentation version requires `knowl.documentation.publish`, because importing immediately publishes that version. Explicit custom API policies remain additional host constraints. Generated coarse defaults yield to these granular checks, so a contributor can submit without receiving review or approval privileges.

A missing authorizer denies protected operations, except when the endpoint is protected by an explicitly configured ASP.NET Core policy. ASP.NET Core requires authorization middleware to execute those endpoints. A configured authorizer's denial or provider failure never falls back to a host policy. `KnOwlDenyAuthorizer` makes denial explicit. `KnOwlDevelopmentAuthorizer` requires the actual host environment name and rejects Production, Staging and unknown environments; use it only through deliberate Development/Testing composition. Runtime status retains its existing health behavior and any host fallback policy.

The WolfAuth adapter resolves the active actor and policy version, rejects malformed/degraded decisions, and persists denied attempts before reporting the result. Audit persistence failure remains closed. Visibility-only queries set `RecordAttempt = false`; they do not grant access to subsequent requests. Failures return a generic forbidden response without exposing provider errors.

## Host UI and optional composition

The shared UI installs a request-scoped page filter. KnOwl pages declare read permissions and each write handler declares its own action. A new write handler cannot inherit read permission as authorization. Bound review actions and lifecycle targets select their specific permissions. The filter applies to KnOwl's three UI modules and explicitly annotated host pages; unrelated host pages retain their existing configuration.

`knowl-permission` hides an action using the same `IKnOwlAuthorizer`; an optional disabled mode retains readable connection labels. Rendering decisions are cached only within that request and use `RecordAttempt = false`. Razor POST handlers, API routes and direct designer host methods independently authorize actual operations. Custom compositions that map designer endpoints must call `UseKnOwlAuthorizationErrors()` before them to return a generic HTTP 403 for `KnOwlAuthorizationException`; both supplied bootstraps install that middleware.

The samples explicitly select `KnOwlDevelopmentAuthorizer` only for the actual Development/Testing environment and otherwise select denial. The Entra-enabled Control Plane sample instead registers the WolfAuth adapter and KnOwl catalog, and requires `KnOwl:Authorization:PolicyVersion` (environment variable `KnOwl__Authorization__PolicyVersion`). Supply the active qualified version; registration creates no assignments. For a custom host, register its scoped `IKnOwlAuthorizer` explicitly without installing WolfAuth, and preserve authoritative checks. Authentication and distribution-node credentials are separate host concerns.

Resource ownership filtering/transfer and complete source/dependency qualification remain separate unfinished acceptance work in the same module. These role checks and examples do not claim ownership completion, a deployed QA/UAT candidate, or public publication.
