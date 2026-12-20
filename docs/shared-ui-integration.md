# Shared UI composition

The current local integration candidate uses Zoorce `1.4.1-ec5.10` across its
twelve net9/net10 modules. The owning feature retains immutable packages,
framework/consumer checks, browser evidence and actual qualification limits.
Earlier package references below describe incremental implementation milestones.
The public release marker remains unchanged.

EC-14 introduces `KnOwl.WebUI.Shell`, a UI-only Razor library referencing the
verified local Zoorce package set `1.4.1-ec5.3` (including the storage-denied theme fix). Control Plane and Runtime WebUI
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

EC-15 replaces both duplicated layouts with wrappers around `_ZoorceLayout`.
The shared frame owns sidebar, top bar, command palette and theme controls. Existing
page scripts/static dependencies remain during incremental page-family migration.
A UI-only request-scoped account adapter retains the existing WolfAuth registration
and authenticated-principal gate; headless consumers acquire no new UI dependency.
The shared theme bootstrap/bridge keeps legacy embedded-tool/theme event consumers
working while Zoorce owns the actual control. EC-17 qualifies preference migration
and complete palette compatibility. Page-family qualification remains in the route register.

Local restore/build uses the owning feature's `artifacts/NuGet.Config`, which lists
its local package feed plus nuget.org and avoids missing inherited workstation
sources. No public package publication or release-marker changes were made.

Verification: compile both KnOwl UI compositions against the shared package set;
focused tests cover host branding/home, scoped menu customization/PathBase,
Runtime destinations, shared component discovery and host-provider overrides.
Evidence is retained in the feature's artifacts/integration-tests directory.

Layout verification: 28 routed/rendering, registration, theme-option and page-owned
markup tests passed on net10. Existing authenticated/unauthenticated menu behavior
was retained; assertions now inspect the shared menu marker. The obsolete test
requiring Runtime to duplicate sidebar HTML was removed in favor of routed behavior
coverage. The SQL Control Plane candidate at port 5184 passed actual branding/image,
home/menu navigation, theme synchronization, designer opening/cancellation and mobile
navigation checks without console errors. Evidence: artifacts/shared-layout.

Rollback: return to the previous KnOwl packages/configuration. Infrastructure and
Athena data do not need to be reverted for this registration-only change.
