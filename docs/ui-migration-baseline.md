# KnOwl shared UI migration baseline

EC-12 / EC-5, captured 2026-12-16 before modifying KnOwl presentation.

## Sources and actual browser evidence

KnOwl source: `eeac21a3862cb025ff4ca4dc797adcb8941536e3`. Its unchanged SQL
Control Plane sample ran on shared Elysium dev Athena at port 5181. Existing
control-plane/documentation migrations and demo seeding completed. Browser checks
covered the custom `/company/home`, Event empty catalog, New Event ButterMorph
designer opening/cancellation and both color modes. Desktop captures use 1280x720;
the narrow capture uses 390x844. Browser console errors: none in this captured journey.

Krackend reference: `cdfb2520cd6bf3f8c2aaa59300aef3dd2d6661ec`. A local reference
harness at port 5182 renders its actual `_OrchestratorZoorceLayout`, configured
theme adapter and current shell/catalog assets. It uses Krackend's existing
Zoorce 1.4.0 package dependency. The harness has illustrative content, no domain
backend or new database. It is evidence for layout/theme/shared component behavior,
not a claim that Krackend's orchestration workflows were exercised. Its light/dark,
shared dialog opening/cancellation/focus return and narrow layout were captured;
no browser console errors were recorded.

Evidence location: `C:\elysium\Features\Active\KnOwl-UI-Zoorce-Migration\artifacts\visual-baseline`.
The feature also retains source projects for the reference/branding harnesses.
No Krackend source changes were made; its existing untracked document is preserved.

## Selected visual treatment

- Use the shared Zoorce application frame and Verdant semantic treatment used by
  Krackend, retaining KnOwl's own identity, domain navigation and configured home.
- Preserve explicit host palette overrides rather than replacing them with preset
  colors. Map semantic surface, text, border, code and state tokens consistently.
- Reuse shared sidebar/top bar, headings, cards, typed fields, actions, badges,
  dialogs and notifications; missing generic capabilities belong in Zoorce.
- Keep spacing, typography and interaction consistent with the actual shared
  components. Preserve semantic light/dark behavior and keyboard-visible focus.
- Hide sample availability copy when no real signal supplies it. Preserve image
  branding, host paths and authentication-disabled/enabled compositions.
- Preserve Bootstrap only for components/third-party integrations still requiring
  it during incremental migration. Domain handlers and data semantics stay intact.

## Workflow acceptance checklist

The [route register](ui-route-coverage.md) assigns every route-bearing Razor file.
Each owning story records behavior and browser verification before qualification:

| Area | Preserve and verify | Owner |
|---|---|---|
| Shell/home | Host branding/home, navigation/groups, narrow sidebar, placeholders/status pages | EC-13 |
| Theme | Current mode, saved preference migration, host palettes, embedded tool propagation | EC-17 |
| Identity | Claims/menu, logout/return URLs, optional sign-in and renderer overrides | EC-21 |
| Catalogs | Search/clear, open item, empty/no-result states, actions and keyboard access | EC-25 |
| Authoring | Existing binding/ModelState, valid/invalid submission, versions and confirmations | EC-29 |
| Distribution | Environments/nodes/artifacts/releases, dialogs and failure feedback | EC-33 |
| Designers | Open/save/cancel, draft recovery, origin/context guards, live theme without draft loss | EC-37 |
| Documentation | Browsing/creation, reader/search/TOC/focus, redirects and source/ZIP downloads | EC-41 |
| Runtime | Home customization, artifact search/details, empty/error states | EC-45 |
| Connections | Five steps, Push/Pull/Hybrid, credentials, validation, cancel/reopen and focus | EC-49 |

Baseline captures do not replace end-to-end migration evidence. EC-53 requires the
accepted framework/package matrix and full story coverage; EC-54 records package,
configuration, preference migration and reviewed cleanup/rollback details.
