# Shared distribution presentation

EC-34 composes existing environment, runtime-node, artifact and release boards and
release details with shared cards, menus, badges, search and empty messages.
Native links remain links; artifact detail cards use the shared keyboard/card
activation event. Existing node metadata attributes, artifact grouping, payload
hash formatting, release actions and target states remain owned by their current
application code. No paging, sorting or domain API is introduced.

Search preserves `search`, the selected artifact `groupKey` and release-detail
`id`. Counts use the existing filtered release-card projection; views that did not
show counts still omit them. Distribution enums and serialized release-card status
strings map through presentation-only shared badge adapters.

The focused net10.0 route/markup run passed 43 tests, including four no-match/clear
queries and a rendered artifact detail card with the shared activation contract.
Evidence: `artifacts/distribution-tests/distribution-surfaces-final.trx` in the
active feature context.

EC-35 replaces the seven distribution Bootstrap modals with `knowl-dialog`, which
composes native Razor content through the shared `ZoorceDialog` component. Its
accessible name, close/backdrop behavior, Escape handling and focus containment
come from the shared library. Environment and release text fields use the same
typed field adapter as authoring. Runtime wizard controls retain their names,
identifiers, credential packages and existing AJAX submission boundaries.

Control Plane status messages use dismissible shared messages; runtime-node AJAX
feedback uses shared toast APIs. A shared confirmation partial and small native
submission bridge preserve the original submitter, validation and antiforgery.
Cancellation never submits; confirmation resumes once. Host layouts that omit the
shared dialog retain native browser confirmation. Catalog deactivation actions use
the same confirmation presentation as version status transitions.

Browser qualification found initial Shift+Tab escaping the shared dialog. Zoorce
now contains initial and boundary navigation, includes native form fields, skips
hidden wizard steps and avoids stealing focus when an already hidden dialog is
closed. Immutable local package revision `1.4.1-ec5.7` contains the correction.
Interactive and error-path qualification is recorded separately under EC-36;
manual QA remains required before acceptance.

EC-36 qualification passed 203 combined route, page-model, distribution-security,
release, delivery and connection-wizard tests on net9.0. Net10.0 passed 148
distribution tests followed by 102 route/wizard cases after restoring the two
script-owned status targets. Delivery coverage includes downstream failures,
invalid credentials, disabled nodes and Hybrid fallback. Thirteen KnOwl and 27
shared JavaScript cases passed. Actual browser checks on shared dev Athena covered
environment creation/edit/cancel, disabled Pull-node persistence, policy progression,
credential prerequisite errors, node details, release empty state, confirmation
cancel/Escape, keyboard containment and visible light/dark feedback. Qualification
console errors were empty. Evidence is retained in the feature's distribution-tests
folder; narrow-screen qualification is still tracked separately under EC-28/53.

No schema or infrastructure change is required. Rollback restores the prior UI
package while retaining the same stored contracts, artifacts and release handlers.
