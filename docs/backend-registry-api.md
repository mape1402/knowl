# Backend registry read API

The Control Plane exposes versioned registry operations under `/api/v1/control-plane/registry`. Configure `KnOwlApiAuthorizationOptions.RegistryReadPolicy` and `RegistryWritePolicy` for these routes; the existing fallback policy also applies when configured.

* `GET /contexts/{contextKey}/versions/{versionNumber}` returns the exact bounded-context registration.
* `GET /contexts/{contextId}/services/{serviceKey}/versions/{versionNumber}` returns the exact service registration and its explicit environment IDs.
* `GET /contracts/{event|command}/{contractKey}/versions/{versionNumber}/owner` returns the explicit context and optional service owner for that exact contract version.

Successful reads return HTTP 200 with the registry contract as JSON. A missing version or unassigned owner returns 404. Invalid types and inputs return 400. An ambiguous or inconsistent owner mapping returns 409; callers must not choose a guessed owner. Contract keys and versions are exact.

`POST /contexts` registers a context version with `key`, `versionNumber`, `ownerTeam` and `lifecycle`. `POST /contexts/{contextId}/services` adds `environmentIds` for a service version. Both return the created registration and its read location. `POST /contracts/{event|command}/{contractKey}/versions/{versionNumber}/owner` accepts `boundedContextId` and an optional `serviceId`, and returns 204. Invalid input returns 400; duplicate versions, missing parent/environment/contract and conflicting ownership return 409. Existing ownership is never silently replaced.
