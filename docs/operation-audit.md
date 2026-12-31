# Operation audit and host integration

EC-179 / EC-184 / EC-185 extend the EC-177 security module. KnOwl records product operations; WolfAuth retains identity and governance persistence. This API/library delivery adds no Themis administration screens and does not change distribution-node credentials.

## Composition and trusted context

The existing Control Plane, Documentation and Runtime EF registration methods now register a scoped `KnOwlAuditContext`, the corresponding persistent partition, `KnOwlOperationAuditWriter`, `KnOwlAuditBoundary` and `KnOwlAuditQueryService`. Co-hosted modules share the scope and query all configured partitions. No transient production fallback is registered. Custom storage hosts implement `IKnOwlOperationAuditStore` and explicitly register the same scoped context, writer, boundary and query service; `KnOwlInMemoryOperationAuditPartition` is an explicit test/development option only.

API and Razor authorization boundaries prepare one valid `X-Correlation-ID` GUID before authorization, then bind the verified authorizer actor or authenticated host principal. Stable claim preference is `knowl:actor_id`, `oid`, name identifier, `sub`, then authenticated name. An unauthenticated request is `anonymous`. The actor cannot come from an actor header or request body. Background/direct-service hosts initialize their scope with their trusted actor and optional GUID before resolving/executing work; an uninitialized background scope is explicitly `system`. Reusing one scope for different actors is unsupported.

Successful persistence captures only actor/action, product identifiers, canonical owning root, version/artifact references, UTC time, result, logical operation ID and correlation GUID. It never copies schemas, documents, content blobs, descriptions, tokens, connection strings, arbitrary request metadata or exception text. The typed mappers cover contract definitions/versions, review decisions/application/abort, artifacts, releases/items/targets/attempts, documentation metadata/publish/withdraw and runtime activation. Lifecycle scopes preserve promotion and explicit review actions across nested saves. A successful audit row is committed in the same save as business changes; generated successes are detached on failure. Retained rows cannot be edited or deleted through these contexts. API/Razor denied and failing attempts use an isolated context and cannot accidentally save pending business changes. Existing provider transaction limitations remain provider limitations; this does not claim a cross-database transaction.

## Optional WolfAuth

`AddKnOwlWolfAuthAuthorization` also registers the read-only `KnOwlWolfAuthAuditSource`. It reads the existing `IWolfAuthAuditStore`; it does not add another identity/ownership database or intercept commits. Authorization denial/override evidence and product outcomes share the scoped actor and GUID. Committed KnOwl ownership-created/transferred events are projected into the operation view, retaining their real administrator, time and result. They are excluded from the identity projection, so they do not appear twice. Foreign or invalid ownership roots are excluded.

Older WolfAuth ownership events lack request correlation. For those records only, the retained event GUID identifies the individual event; no cross-event request relationship is fabricated. Identity events without an existing valid correlation are excluded from the correlated view. Sign-in/session events remain solely in the WolfAuth identity stream. A custom host without WolfAuth supplies its own authorizer and may explicitly record a host-owned ownership operation with the writer; it must not replicate WolfAuth governance when WolfAuth owns the resource.

## Query and JSON export

Each configured module exposes `GET /api/v1/{control-plane|documentation|runtime}/audit` and `/audit/export`. Both accept `take` (1–100, default 25), exact `actorId`, nonempty GUID `correlationId`, canonical `resourceKey` and `includeIdentity` (default true). Export returns the same filtered projection as a downloadable JSON file.

`knowl.audit.read` is an explicit Operator/Administrator catalog capability; installing the catalog assigns no role. Every operation must also pass its current view permission and ownership check **before** the result limit. A direct query for an inaccessible root is 403. Optional identity evidence additionally requires `knowl.security.read` and a visible operation with the same actor/correlation and compatible resource root. Internal permission metadata and WolfAuth messages/profiles/arbitrary metadata are not exported. There is no anonymous audit endpoint, implicit ownership override, historical-ownership bypass or automatic grant.

This is a bounded recent window: each configured partition reads at most its latest 1,000 retained events, and the combined visible response returns at most 100. It is not an unrestricted full-history archive, pagination contract or retention policy.

## Additive storage rollout and rollback

No live database is modified by source installation. Before promoting this candidate, the host owner must:

1. Record the source/package/provider versions and back up each affected host database using its existing approved process.
2. Generate and review an additive migration for the updated context model using the host's existing EF migration project and provider. Create the identifier-only tables `knowl_audit.ControlPlaneOperationAudits`, `knowl_audit.DocumentationOperationAudits` and `knowl_audit.RuntimeOperationAudits` only for configured contexts. Each table has a GUID primary key, bounded identifier columns, and timestamp/root/correlation indexes. SQLite uses its supported table mapping without schemas; MongoDB uses each context's distinct audit collection. `EnsureCreated` does not upgrade an existing relational database.
3. Apply the approved additive migration before starting the new binary. Do not drop/recreate shared databases, infer ownership or alter authentication/node secrets. Migrations remain host-owned because these libraries support multiple providers and do not own a host migration history.
4. In shared dev, then the authorized QA candidate, verify persisted successes and denials using a real authorized actor, a same-role non-owner and an explicit background actor. Verify export filtering, failure/retry behavior and optional identity correlation. Preserve versioned evidence with the candidate. A missing audit table or failing audit store is a deployment/configuration failure, not permission to silently discard evidence.
5. For binary rollback, restore the previous reviewed package set and configuration. Retain the additive audit tables/collections and their data. Do not execute a down migration that deletes evidence. Roll back a business ownership change through the existing audited governance operation with the expected current owner; restoring a binary does not reverse ownership.

The source tests use isolated EF InMemory stores and in-process HTTP hosts. They do not establish a live relational/Mongo migration, QA deployment, human UAT acceptance or public package release. Native private-input qualification and independent exact-revision review remain required.
