# Runtime shared presentation

Runtime uses the same optional `KnOwl.WebUI.Shell` integration as Control Plane.
Home, artifact browsing/detail and connection cards compose shared cards, fields,
messages and actions. Artifact identities, payload snapshots and catalog endpoints
remain Runtime-owned. Legacy detail text that advertised absent singular/latest
routes was corrected to the registered plural exact routes and deployed catalog.

The connection dialog embeds `ZoorceWizard` with five host-owned panels: Basic data,
Policy, Runtime credentials, Control Plane credentials and Verify. The host keeps
native form names, antiforgery tokens, handler URLs and credential/distribution
validation. Shared manual requests commit only after the host accepts a forward
action; backward requests can revisit data. A busy guard blocks duplicate forward
requests. Shared dialogs own Escape, focus trapping and opener restoration.

Conditional flow eligibility is supplied through shared wizard snapshots:

| Policy | Credential steps | Verify |
| --- | --- | --- |
| Push | Runtime credentials | Omitted |
| Pull | Control Plane credentials | Enabled Pull connection only |
| Hybrid | Runtime credentials, then Control Plane credentials | Enabled Hybrid connection only |

`isVisible` controls eligible steps without deleting their form DOM. It does not
authorize an operation. Existing handlers still reject missing prerequisites and
invalid packages. An unsaved connection must be able to request the next step so
the host can save Basic data first; disabling the next rail item would block that
request before validation. Adjacent forward navigation prevents skipping required
steps. The private Bootstrap modal shim and JavaScript grid sizing were removed.

Shared layout assets must include content-version query hashes. The Layout RCL
imports MVC tag helpers so its existing `asp-append-version` declarations execute;
otherwise browsers can reuse an earlier package's JavaScript at an unchanged URL.
Check an upgrade in a previously used browser session, as well as a fresh session.

## Storage and rollout

Follow [shared Athena Runtime storage](shared-runtime-storage.md). Control Plane
and Runtime use separate SQL schemas inside each environment's Athena database.
Do not run Runtime's historical migrations with the Control Plane SQL principal.
Use the shared dev infrastructure for development, then publish the verified
artifact to shared QA. No additional service database or container is required.

## Verification and rollback

Route/page-model tests cover host customization, search/detail, native connection
handlers and invalid inputs. Browser qualification covers conditional flows,
dialog/menu keyboard behavior, attempted values, reopening and light/dark modes.
Keep generated inspection fixtures distinct from proof of release transport.

Record the exact package version, commit, artifact hash and browser/test evidence
in the feature context. Roll back application presentation with its previous
verified artifact and matching packages. Retain Runtime schema/history and use the
same schema configuration. Do not run destructive historical migrations or remove
shared infrastructure as part of a presentation rollback.
