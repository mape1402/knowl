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
Card/menu migration and browser interaction qualification continue in EC-27/28.

This presentation change requires no migration or infrastructure restart. Rollback
restores the previous UI package and retains the existing catalog data.
