# KnOwl visual acceptance reference

Organization: Elysium Coding. Corrective backlog: reopened EC-39/40, EC-96/98/99/100/101/102/104/105 and EC-106.
Implementation branch: feature/EC-96-visual-corrections. Base: 9dd80c54ab83c023841bda1203fa314df65db3c4.
Read-only Krackend reference: cdfb2520cd6bf3f8c2aaa59300aef3dd2d6661ec.
Shared Zoorce dependency: 1.4.1-ec5.10 (source cee62a0).

## Screen mapping

| KnOwl surface | Krackend reference | Required composition |
| --- | --- | --- |
| Events, Commands, Types, Metadata Fields, Type Bundles and Type Mappings | OrchestratorDesign/Orchestrations, Metadata and Domains catalogs | One compact toolbar; real column grid and compact cards; persistent view selector; icon action menu. |
| Contract versions and version details | OrchestrationVersions catalog and details | Compact version identity, status and actions; readable schema workspace. Domain-specific Event/Command content remains KnOwl-owned. |
| Environments, Runtime Nodes, Releases and Artifacts | OrchestratorDistribution corresponding catalogs | Same toolbar, view modes, density and action treatment with domain-specific columns. |
| Documentation catalog and reader | Shared shell and catalog components | Compact catalog cards/grid, shared theme and controls; preserve the reader's search, TOC, focus mode and downloads. |
| Runtime artifacts and Control Plane connections | OrchestratorRuntime Artifacts and DesignNodes | Same grid/card/action pattern; keep native connection and wizard behavior. |
| Reviews catalog, detail and version history | OrchestratorDesign/Reviews and OrchestrationVersions | Review-specific columns, compact two-column workspace, explicit decisions and application states. |

## Visual contract

- Zoorce owns the palette, typography, shell and component primitives. Use the existing Azure preset for Athena, as explicitly requested by the user; retain Krackend composition and shared Zoorce semantics. Do not add a new palette. Legacy CSS names may alias shared tokens; they must not introduce another source of colors.
- Krackend's `orchestrator-catalog.css` is the density reference: card columns `repeat(auto-fill,minmax(min(100%,250px),1fr))`, gap `.75rem`, card minimum height `88px`, padding `.75rem .875rem`, radius `8px`, title `.8125rem`, metadata `.6875rem`, icon `30px`.
- The catalog header in the shared top bar identifies the page. Avoid a second large heading and a separate padded search card. Only the reference search stays compact on the left; count and Grid/Cards buttons stay on the right. Remove added filter/sort dropdowns.
- Use the reference grid's column presentation (Quartz using Zoorce tokens), `45px` rows and `34px` headers, with the infinite row model. Grid and cards preserve the same search/filter state and applicable actions. Changing view must not submit forms or reset the user's context.
- Actions use the compact vertical-ellipsis trigger. Match reference menu padding, radius and font size. Keep the accessible action label and native POST forms/anti-forgery fields. Opening actions must not open the card.
- Cards show icon, name/key, compact actions and relevant state. Descriptions and secondary metadata must not force a large fixed height. Long content must remain readable through the detail view and accessible labels.
- Use light/dark and desktop/narrow comparisons. Record viewport dimensions and meaningful domain differences. Functional tests alone are insufficient evidence of visual acceptance.

## Evidence and rollout

The rejected Events baseline is retained in the owning feature's `artifacts/visual-corrections/before-events-dark.jpg`. The prior reference host was illustrative and did not render the actual catalog; use the new reference catalog host, which loads the real Krackend catalog component, CSS and JavaScript against illustrative records, for component comparisons. Label reference records as illustrative; never present them as live Krackend application data.

Develop and verify with the existing shared Elysium dev services. Promote a versioned candidate to the existing shared QA services after qualification. No infrastructure, schema or database reset is required for these presentation corrections. Application rollback restores the preceding candidate and shared asset versions while retaining Athena data. Manual visual acceptance remains open until reviewed.

## Rejected second pass — controlling interaction requirements

The preceding candidate was rejected by manual QA. Previous functional test counts and illustrative Reviews markup do not establish acceptance. Reuse the existing tickets and estimates; do not count repeated correction as new backlog effort.

- Grid/list/cards use infinite scrolling, stable domain identity and incremental blocks; no paginated UI or initial Cards-to-Grid flash.
- The shared Zoorce navbar owns contextual Back. One standard Zoorce floating create button owns adding an item. Content banners, duplicate titles/actions and added filter/sort toolbars are removed.
- Pointer-opened menus do not preselect/accent Open; keyboard focus remains visible and operable.
- Every card has explicit domain identity and useful metadata. Populated Releases must be exercised, not only its empty state.
- ButterMorph retains native readable scale and fills the available host workspace. Schema detail popups inherit the parent theme and have no second theme switch.
- Reviews must provide a functional full-size immutable schema viewer and the actual Krackend decision/action layout. Do not substitute a raw JSON dump or a text roadmap placeholder as functional proof.
