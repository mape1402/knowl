# Shared embedded designer presentation

The Control Plane maps its fully resolved Zoorce shell palette into ButterMorph's
existing theme options. Light/dark colors, semantic danger and surfaces follow the
shell; legacy branding remains configurable. The standalone ButterMorph host
registration retains its previous behavior. No designer persistence, context,
session or domain API changes are required.

KnOwl composes the iframe returned by `ButterMorphHost.openFrame` into a shared
`ZoorceDialog` workspace. ButterMorph still creates that exact frame, adds embedded
parameters, registers its load/theme handlers and owns designer-session cleanup.
The adapter removes the library's enclosing presentation after placing its frame
in the shared body. Closing delegates to `ButterMorphHost.closeFrame` before the
frame is detached, then restores focus through the shared dialog. The library's
existing frame identity is preserved for session registration and theme broadcasts.
If a custom layout omits the shared workspace, the normal library frame remains
the fallback. No ButterMorph package is forked or published.

Launch URLs, encoded context keys, popup mode, draft retrieval, hidden payload
targets and parent redirect callbacks remain intact. Completion callbacks accept
only the active frame's same-origin messages. Shared dialog disposal is deferred
until existing page callbacks capture their context, and a stale completion cannot
close a newly opened designer. The dialog includes the existing shared color-mode
control so the host can change themes without discarding editor input. Parent
focus containment also handles leaving the embedded frame.

Frame key handling keeps initial/boundary Tab navigation within the shared
workspace and lets Escape close the host from ordinary editor fields. Visible
inner editor dialogs retain their own key handling. Completion disposal uses a
guarded timer, since browsers can run microtasks between message listeners.

The shared host and route tests run alongside the retained ButterMorph adapters
and draft-store cases. Browser completion, cancellation, draft and light/dark
roundtrips are tracked under EC-40. No database migration or infrastructure restart
is involved; rollback restores the previous Control Plane UI package and its host
script while retaining stored definitions and versions.

Actual shared-dev Athena browser qualification saved a custom type and new
version, an Event payload with required metadata, an optional custom field and a
C# type-mapping package. Their callbacks reached the expected detail/catalog and
reopening the mapping retained its selected types. Unsaved values survived live
light/dark changes; cancellation of a saved Event draft retained its original
payload. Browser checks also verified frame removal, scroll/focus restoration,
iframe Tab boundaries, Escape, nested-dialog preservation and zero console errors.
Only explicitly named EC-40 dev fixtures were created; their identities and
retirement instructions are retained in the feature context. No credentials or
deployed artifacts were created by these designer checks.
