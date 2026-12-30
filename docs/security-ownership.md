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

Remaining acceptance includes secondary catalogs, indirect review/artifact/release references, the corresponding UI and direct designer boundaries, documentation ancestry, explicit initial ownership and audited transfer/membership administration, explicit support override, compatible host/Local/Remote composition and migration of existing resources. These remain in the same branch and single module PR; a partial guard is not a release or complete ownership claim.
