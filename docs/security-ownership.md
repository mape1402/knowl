# Ownership implementation — EC-182

This document describes the EC-178 authorization module. Qualification, review and deployment status are recorded separately; source implementation is not human acceptance or a deployed migration.

Ownership uses WolfAuth's existing resource, team, membership and audit contracts rather than a second identity implementation. A subject accesses a team-owned root through membership of its owning team. A personal owner is represented through an explicitly provisioned personal team; a caller-supplied actor or owner hint never grants access.

| Root | Stable resource key | Descendant ownership |
| --- | --- | --- |
| Event definition | `knowl/event/{definitionId:N}` | All event versions inherit the definition |
| Command definition | `knowl/command/{definitionId:N}` | All command versions inherit the definition |
| Schema type | `knowl/schema-type/{typeId:N}` | All type versions inherit the type |
| Metadata field | `knowl/metadata-field/{fieldId:N}` | All metadata versions inherit the field |
| Documentation space | `knowl/documentation-space/{spaceId:N}` | Topics, pages, versions and assets inherit the space |

The current increment binds Control Plane direct-ID event, command, schema-type and metadata operations to their authoritative root route argument. Version operations in those groups use the parent definition ID rather than a version ID. The same `IKnOwlAuthorizer` receives both the operation and the resource key; its WolfAuth implementation delegates ownership decisions to the reusable evaluator and records denied attempts with that key. Missing ownership or non-membership remains closed.

The four root list APIs and Razor index models filter through the same host authorizer before serialization, search and counts. Visibility checks do not create command-attempt audit records. Real WolfAuth evaluator tests cover event/command direct reads, filtered HTTP collections and hidden event search/counts; existing page-model behavior also remains qualified.

Existing definition Razor pages bind reads and mutations to handler IDs or the same form-bound root used by the business handler. Collection GETs keep their per-row filtering. A coarse host role policy cannot substitute for an ownership provider. Direct designer adapters check roots for definition/version load and save, filter persisted type/metadata catalogs and derive stored parent IDs before exposing event/command versions, review snapshots or artifacts. Legacy business fixtures now provide the mandatory persisted definition IDs; negative cases use the real WolfAuth evaluator.

API and Razor lifecycle mutations validate that the supplied version belongs to the authorized parent before invoking promotion. Documentation APIs resolve keys, pages and assets through persisted space/topic/page/version ancestry before read, import, source or package operations. Space collections filter before projection/search; canonical Razor pages bind their space ID and validate their hierarchy, while legacy redirects check their stored parent space before returning navigation identifiers. Asset checks run before opening the content stream.

Creation/version forms also filter stored schema and metadata catalogs before serializing choices; referenced-schema validation uses the same visible roots. Shared primitive vocabulary is not an owned persisted resource.

Normal resource authorization rejects WolfAuth's implicit global Administrator ownership override. A host may deliberately supply `KnOwlAuthorizationRequest.OverrideReason` for an identified resource. This field is intent, not a privilege or actor: the adapter evaluates both the ordinary operation permission and `knowl.security.override` through WolfAuth's normal evaluator in the current policy version. It never copies grant or membership administration. A granted override requires durable audit with the actual actor, resource, permission, policy and reason, even when `RecordAttempt` is false; audit failure denies the operation. Ordinary API/Razor bindings do not populate this server-side intent from request bodies. A host support workflow must opt in explicitly; Themis screens remain separate.

Review API detail/actions resolve the stored definition root after role checks; event/command submissions resolve the actual version parent. Review Razor detail/actions check that same root. The API and Razor catalog scan metadata-only pages, filter owning roots and then calculate visible pagination and totals. Hidden reviews never contribute to catalog counts or infinite-scroll headers.

Artifact/deployed-artifact catalogs filter original definition roots before projection, grouping and counts. Builds resolve the actual version parent. Legacy `CommandRequest` and `CommandReply` artifacts inherit the same command-definition key as unified commands. Release creation, planning and execution require access to every selected/stored contract root; Razor release lists and selectors apply the same checks. A push target must also belong to its referenced release. Missing artifact ownership stays closed; an unloaded navigation may resolve through its authoritative repository.

Runtime administration retains the original definition key on imported artifacts. Administrative API and Razor lists filter before grouping/counting, exact reads check the original owner, and denied details never populate the readable page model. Published consumer catalogs and distribution node credential/token protocols remain separate host-controlled surfaces; this module does not invent a node authentication scheme.

## Explicit registration and administration

Ownership is not inferred from creation, a display name, a role or an existing Active version. New and legacy unregistered roots stay closed. A host registers an explicit owning team through the existing `IWolfAuthGovernanceService`; it must not silently assign all old resources to an administrator. The host obtains the acting administrator from its authenticated subject accessor, never an actor field in a request. A minimal registration is:

```csharp
var resourceKey = new KnOwlResourceKeyFactory().Create(KnOwlResourceKind.EventDefinition, definitionId);
var result = await governance.ApplyAsync(authenticatedAdmin.SubjectId, new WolfAuthGovernanceChange
{
    Operation = WolfAuthGovernanceOperation.CreateOwnership,
    Ownership = new WolfAuthResourceOwnership { ResourceKey = resourceKey, TeamKey = approvedTeamKey }
}, cancellationToken);
```

The consuming host treats `Succeeded == false` as a denial and does not report registration as complete. It uses the same service's `TransferOwnership` with both the expected and destination team keys; updating a catalog object is not a transfer. `AddMember` and `RemoveMember` affect the owning team's membership, hence **every resource owned by that team**, rather than adding a private per-resource owner list. Subject ownership uses an explicitly provisioned personal team. The existing governance service enforces its named read/manage/transfer capabilities and persists actor/policy-bound change audit. Declaring KnOwl's catalog does not grant those system capabilities. A KnOwl administration workflow also checks its corresponding application permission and presents only the intersection with the authorized governance snapshot's capabilities.

Consumer tests use the original qualified WolfAuth `0.0.0-build.52847958632.1` packages from source `fbdd1cd671cc75967ae85aac73040e92afef93fd`. Real governance and evaluation prove initial registration, refused unauthorized transfer, successful explicit transfer, membership addition/removal, changed access and durable administrator audit for all five KnOwl roots. The directory fixture supplies data only; it does not implement the decision or administration algorithms. No separate KnOwl assignment administration or Themis screen is added.

## Host composition and migration

- With WolfAuth, configure its authenticated subject accessor, permission registry with KnOwl metadata, authoritative ownership/team stores, audit unit and explicit policy version before `AddKnOwlWolfAuthAuthorization`. Local and Remote evaluators use the same KnOwl request contract and canonical keys. Hosts configure the existing governance Local/Remote service for administration; client caches are not an ownership authority.
- Without WolfAuth, supply `IKnOwlAuthorizer` and equivalent explicit ownership/audit controls in the host. KnOwl core does not reference WolfAuth implementation packages. Missing configuration denies access. The permissive adapter requires an explicit Development, Testing or Test environment and rejects Production/Staging.
- Before migration, inventory existing definition/space IDs from an authorized source, review the root-to-team mapping and preserve an authorized WolfAuth state backup. Register teams/known members and explicit root owners through governance. Do not duplicate versions or transfer ownership by changing KnOwl Active flags.
- Qualify each root with an authorized owner and a non-owner holding the same application role: visible list/count/detail versus hidden/403, and no mutation on denial. Unmapped or unverifiable roots remain closed. Preserve the selected policy version and source/package identities with the deployment candidate.
- Roll back an incorrect transfer through another explicit audited transfer using the expected current team; restore memberships through audited governance operations. Retain change history. Restore the prior reviewed application/package candidate separately. No automatic identity grants, data migration, deployment or audit deletion is performed by installing the library.

Themis administration screens remain separate product work. Hosts may expose the existing protected governance API or consume the service directly; this module does not add a second identity or assignment management surface.
