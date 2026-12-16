# Shared KnOwl theme compatibility

EC-18 maps Control Plane and Runtime UI options through DI configuration adapters
into Zoorce semantic palettes. Existing public option names, light/dark palettes,
legacy shorthand setters, branding and validation remain supported.

## Defaults and explicit overrides

UI defaults deliberately follow the selected Verdant shared reference in both
modes. Every valid host-configured value takes precedence, including an explicitly
chosen color that equals the former default. We do not infer whether a value was
configured by comparing it with the old purple/blue defaults.

The adapters map accent/hover, sidebar, canvas, surface, foreground/muted, border,
subtle, code and shadow colors. Related elevated/accent-soft/code-control values
are derived when the host customizes their source colors. Shared semantic status
and analytical colors remain owned by the base palette. Accent foregrounds are
selected for contrast. Invalid hex colors fall back to the corresponding documented
UI default, matching the legacy option contract.

The wrappers temporarily retain KnOwl/Bootstrap CSS generated from these same
public palettes. Shared navigation/components consume `--z-*`; transitional pages,
documentation and embedded tools retain their `--knowl-*`/Bootstrap inputs until
their migration. The brand-background option remains effective through its legacy
token because the shared palette has no separate brand-band token.

The default color change is intentional presentation migration. Hosts that want
the previous colors can set them explicitly through the existing public options.
The public default light/dark mode is unchanged. Headless modules receive no UI
or theme dependency through this change.

## Preference and lifecycle qualification

The shared bootstrap migrates a valid `knowlThemeMode` only when no valid
`zoorce-theme` exists. The shared mode remains authoritative afterward; the original
legacy key is retained for rollback but is not kept as a second active preference.
Blocked storage keeps the configured/in-memory mode usable. The shared Zoorce
lifecycle notifies the compatibility bridge, which updates KnOwl/Bootstrap mode
attributes, embedded ButterMorph and documentation listeners once. The reader's
theme action delegates to `Zoorce.setTheme` rather than maintaining its own state.

Legacy shell/theme fallbacks remain inactive when the shared layout is selected,
preserving host-owned old layouts while preventing competing controllers in the
migrated UI. Sidebar fallbacks exit before touching storage if their old controls
are absent. The shared shell's theme persistence failure no longer interrupts
control updates or lifecycle notification.

JavaScript verification: seven KnOwl bootstrap/bridge cases passed, including
canonical precedence, legacy migration, invalid values, denied storage and single
embedded notification; all fifteen Zoorce JavaScript tests passed, including its
blocked-storage theme regression. EC-20 still owns actual browser visual states,
first render, persistence across reload and designer/documentation qualification.

Run `node --test tests/js/knowl-shell.test.cjs` in KnOwl and `npm run test:js` in
zoorce. These are behavior checks of the actual scripts, using isolated page mocks.

Rollback uses the prior verified KnOwl/shared UI packages and configuration.
No database or infrastructure rollback is required for theme presentation.
