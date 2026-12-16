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

The shared bootstrap and bridge introduced with EC-15 coordinate legacy embedded
consumers with the Zoorce mode. EC-19/EC-20 qualify canonical preference precedence,
one-time legacy preference migration, blocked storage, repeated toggles and
documentation/designer behavior. These checks remain pending while palette mapping
is implemented; this document does not claim full theme qualification.

Rollback uses the prior verified KnOwl/shared UI packages and configuration.
No database or infrastructure rollback is required for theme presentation.
