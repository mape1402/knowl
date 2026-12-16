# Shared catalog migration

EC-26 replaces the duplicated header/search structure of Custom Fields, Data
Types, Type Bundles, Type Mappings, Events and Commands with common typed partials.
Search uses Zoorce card/text-field components, native GET submission and shared
clear actions. Existing `search` binding, field IDs, server filtering, result
counts, item URLs and designer metadata remain owned by their existing handlers.
Empty/no-match feedback uses shared messages and keeps existing creation actions.
Headers and search wrap at narrow widths; no paging/sorting API is introduced.

`Contracts/ButterMorphDrafts` is an existing payload/created-item transfer endpoint,
not a searchable draft catalog: its Razor file contains no list or visual content.
Its handlers and transfer semantics are preserved for designer qualification in
EC-40; this UI migration does not invent a new catalog or change that API.

The focused route suite passed 19 tests on net10.0, including six catalog no-match
GET requests and four matching-query/count checks. Evidence:
`artifacts/catalog-tests/catalog-structure.trx` in the active feature context.
EC-27 composes item bodies inside Zoorce cards, semantic badges and shared
dropdown menus. Native POST forms and antiforgery fields are supplied as Razor
menu content, preserving their exact handlers and designer attributes. Title links
or designer buttons expose keyboard access in addition to existing card clicks.
System-type action restrictions remain intact. Empty Type Bundle/Mapping fixtures
were expanded to representative items so their actual forms are exercised.

Local shared packages `1.4.1-ec5.4` contain the backwards-compatible menu content
slot and a fix that preserves `aria-expanded=true` on the currently opened menu.
Zoorce builds passed on net9.0/net10.0 with zero warnings/errors; 136 existing
net10.0 tests and all 17 JavaScript tests passed. The integrated KnOwl route,
identity and catalog suite passed 46 net10.0 tests, including every native catalog
POST handler/token and system-type restrictions. Evidence:
`artifacts/catalog-tests/catalog-components.trx`, `catalog-shared-components.trx`
and `menu-accessibility-js.txt`. Browser qualification continues in EC-28.

EC-28 upgraded to local shared packages `1.4.1-ec5.5` after actual browser testing
found that Enter did not activate native menu entries. Explicit Enter/Space and
directional/boundary-key handling now preserves native actions and skips hidden or
disabled entries. All 22 shared JavaScript tests and 28 integrated KnOwl route tests
passed. Browser ArrowDown/Enter opened the existing type detail; the next arrow
focused New version and Escape restored the trigger. Final console errors: zero.
All six catalog no-match searches and Clear navigation passed against dev Athena;
the sample type query returned the two expected results out of twelve.

Light/dark desktop screenshots and JSON evidence are retained under
`artifacts/catalog-tests/browser`. Narrow verification is still pending: the
documented viewport override was ignored by existing and fresh in-app browser tabs
(observed width remained 1280), and the native Chrome fallback remained minimized
through its documented API. No narrow screenshot is claimed as passed evidence.

This presentation change requires no migration or infrastructure restart. Rollback
restores the previous UI package and retains the existing catalog data.
