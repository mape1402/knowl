# Shared authoring and version presentation

EC-31 applies typed shared fields to the existing editable pages and hidden
payloads, preserving PageModel names, ModelState, antiforgery and ButterMorph IDs.
Shared card/menu tag helpers compose their native child Razor content through
Zoorce rather than rebuilding forms or translating POST actions into client-only
commands. Existing version transitions, deactivation restrictions, view/edit
destinations and designer context attributes remain owned by their current code.
Version cards expose native title links for keyboard access; shared semantic
badges retain the current lifecycle labels. This migration does not alter reviews
or promotion rules.

Version search reuses the common search composition while carrying the existing
entity ID as a hidden value, including query-bound Event/Command routes. Existing
numeric bounds, text lengths and script IDs remain explicit. The field-kind
property uses a non-nullable Auto value so Razor can bind enum literals correctly
while still inferring booleans. Existing model-provided display names remain intact.

Legacy metadata/type form partials remain available for host consumers even
though the current in-repo pages enter their specialized designers instead. The
dynamic schema template retains its cloning selectors and native inputs with
shared field/button styling. Its Bootstrap modal compatibility is retained until
all host consumers can be qualified; this is not a new active authoring flow and
those assets must not be removed solely because the current views do not call it.

Initial qualification passed 39 route/form tests. The broader EC-32 run passed
212 of 215 cases; three new invalid-POST cases exposed a shared Razor ARIA bug:
`aria-invalid="aria-invalid"` was rendered instead of an explicit boolean string.
Zoorce commit 2175e5d fixes the four affected field templates. Its net9/net10 builds
passed with zero warnings/errors and 136 C# tests passed. Local packages
`1.4.1-ec5.6` carry the fix. The final integrated net10.0 run passed all 215 tests,
including actual native valid/invalid edit submissions, attempted-value/error
rendering, unchecked booleans and rejected posts without antiforgery tokens.
Existing designer tests cover metadata/type create/edit/version branches and
event/command payload success/failure behavior. Evidence:
`artifacts/authoring-tests/authoring-submissions-final.trx` in the active context.
The same 215-test suite passed on net9.0. The final net10.0 suite includes the
additional single-caption regression and passed 216 tests (`authoring-qualified.trx`).
Feature-wide qualification continues before the final UI handoff.

The dev Athena browser verified the actual invalid type-name submission: attempted
name and description retained, explicit `aria-invalid=true`, validation message,
light/dark renderings and unchanged stored type after returning to detail. Version
search retained its hidden entity ID; Clear and keyboard menu opening reached the
existing version detail. Console errors were empty. The same check found a duplicated
boolean label: KnOwl has one caption, so the adapter now supplies the shared checkbox
caption slot alone rather than also adding a second field label.

No database migration is needed. Rollback restores the prior KnOwl UI and shared
package versions while retaining the same stored payloads and server handlers.
