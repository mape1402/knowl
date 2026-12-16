# Shared UI composition

EC-14 introduces `KnOwl.WebUI.Shell`, a UI-only Razor library referencing the
verified local Zoorce package set `1.4.1-ec5.2`. Control Plane and Runtime WebUI
reference this module; headless domain/application/API/storage projects do not.
All three KnOwl UI integration projects retain net9.0/net10.0.

The shared registration adds Zoorce component application parts, DI services and
the HTTP context accessor. Each composition supplies explicit navigation and
shell-option adapters. Control Plane adapts its existing scoped menu, including
host modifications and groups. Runtime retains Home, Artifacts and Control Planes.
An explicitly registered host navigation provider takes precedence over defaults.

Application title, image/icon branding, home route and configured default mode
come from existing public KnOwl options. Host-relative brand/home paths use MVC's
content URL resolution. Sample sidebar availability copy is disabled. Verdant is
the base preset; exact palette override and theme preference compatibility are
qualified by EC-17/EC-18/EC-19. Registration does not change endpoint or domain APIs.

The existing layouts are migrated separately in EC-15, with page-family migration
and qualification tracked in the route coverage register. Until that step, existing
presentation remains active while the new components are discoverable.

Local restore/build uses the owning feature's `artifacts/NuGet.Config`, which lists
its local package feed plus nuget.org and avoids missing inherited workstation
sources. No public package publication or release-marker changes were made.

Verification: compile both KnOwl UI compositions against the shared package set;
focused tests cover host branding/home, scoped menu customization/PathBase,
Runtime destinations, shared component discovery and host-provider overrides.
Evidence is retained in the feature's artifacts/integration-tests directory.

Rollback: return to the previous KnOwl packages/configuration. Infrastructure and
Athena data do not need to be reverted for this registration-only change.
