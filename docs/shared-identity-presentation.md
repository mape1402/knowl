# Shared identity presentation

EC-22/23 keep authentication owned by the host and WolfAuth. UI composition adds
the scoped shared user-menu adapter and optional Razor sign-in renderer; the
headless WolfAuth assembly has no shared UI reference. Adding UI alone does not
enable authentication or map its endpoints.

The menu retains existing name/email claim precedence, hides for anonymous or
authentication-disabled hosts, and uses configured logout/return-parameter options
with the request PathBase. An explicit host `IUserMenuProvider` is retained.

UI registration replaces only the built-in login renderer. Host-provided
`IKnOwlLoginPageRenderer` registrations win before or after UI composition. A host
can still set `MapLoginEndpoint = false` and supply its own login page. Login,
challenge, logout, authentication schemes and return-URL normalization continue
through the existing WolfAuth endpoints; the shared view only presents their
configured challenge destination. Its standalone layout uses shared theme/assets
without rendering the application navigation.

The focused net9.0 and net10.0 runs each passed 36 tests: actual Razor login output, registration
orders, custom renderer/endpoint, disabled/headless options, configured paths and
parameters, PathBase assets, local-return fallback, existing auth handlers and
Control Plane/Runtime route/account rendering. Evidence is retained in the
feature's `artifacts/identity-tests/identity-net10-final.trx` and `identity-net9.trx`. An additional browser
harness built successfully, but automatic approval review rejected its launch
with only `blocked by policy`; it was not started. The actual existing development
host and integrated TestServer remain available for subsequent qualification.

No schema or infrastructure change is required. Roll back the UI packages to the
previous verified versions, or register a host renderer to keep host-owned sign-in.
