# Ownership implementation — EC-182

This is an unfinished part of the existing EC-178 authorization module. It does not claim that all UI/designer paths, documentation, creation or ownership administration are already constrained.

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

Remaining acceptance includes explicit initial ownership and audited transfer/membership administration through existing WolfAuth governance, compatible host/Local/Remote composition and migration guidance for existing resources. These remain in the same branch and single module PR; a partial guard is not a release or complete ownership claim.
