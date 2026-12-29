# Backend registry read API

The Control Plane exposes versioned registry operations under `/api/v1/control-plane/registry`. Configure `KnOwlApiAuthorizationOptions.RegistryReadPolicy` and `RegistryWritePolicy` for these routes; the existing fallback policy also applies when configured.

* `GET /contexts/{contextKey}/versions/{versionNumber}` returns the exact bounded-context registration.
* `GET /contexts/{contextId}/services/{serviceKey}/versions/{versionNumber}` returns the exact service registration and its explicit environment IDs.
* `GET /contracts/{event|command}/{contractKey}/versions/{versionNumber}/owner` returns the explicit context and optional service owner for that exact contract version.
* `GET /capabilities/{capabilityKey}/versions/{versionNumber}` returns the exact capability, its explicit owner and maturity, and all registered provider services. `isOrphan` and `hasMultipleProviders` expose missing or ambiguous providers; no provider is selected implicitly.
* `GET /contracts/{event|command}/{contractKey}/versions/{versionNumber}/flow` returns the explicit owner, producer, consuming services and consuming orchestration identities. `isOrphan` indicates that no producer has been declared; empty consumer lists are returned as empty lists. No participant is inferred.
* `GET /services/{serviceId}/operations/{operationKey}/versions/{versionNumber}` reads one operation owned by the exact registered service version, including its transport, contract references and authentication requirements.

Successful reads return HTTP 200 with the registry contract as JSON. A missing version or unassigned owner returns 404. Invalid types and inputs return 400. An ambiguous or inconsistent owner mapping returns 409; callers must not choose a guessed owner. Contract keys and versions are exact.

`POST /contexts` registers a context version with `key`, `versionNumber`, `ownerTeam` and `lifecycle`. `POST /contexts/{contextId}/services` adds `environmentIds` for a service version. Both return the created registration and its read location. `POST /contracts/{event|command}/{contractKey}/versions/{versionNumber}/owner` accepts `boundedContextId` and an optional `serviceId`, and returns 204. Invalid input returns 400; duplicate versions, missing parent/environment/contract and conflicting ownership return 409. Existing ownership is never silently replaced.

`POST /capabilities` registers `key`, `versionNumber`, `ownerTeam`, and `maturity` without fabricating a provider. `POST /capabilities/{capabilityId}/providers` accepts an existing `serviceId`; duplicate links and missing capabilities or services return 409. A version can have multiple providers, which remain visible to callers.

For an existing contract version, `POST .../producer` accepts a registered `serviceId`, `POST .../consumer-services` accepts a registered `serviceId`, and `POST .../consumer-orchestrations` accepts an orchestration `key` and `versionNumber`. Successful registration returns 204. An existing producer is not replaced; duplicate links and missing contract or service versions return 409. Invalid identity values return 400.

`POST /services/{serviceId}/operations` manually registers an operation with `key`, `versionNumber`, `transport` (`http` or `grpc`), the corresponding HTTP method and path or RPC name, optional versioned request/response contract references, and an explicit `authenticationRequirements` list. It returns 201, 400 for invalid details, or 409 for a missing owner or duplicate operation version.
