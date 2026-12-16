# Contract Reviews

KnOwl reviews Event and Command versions through **Request → Inspect → Approve or Reject → explicit Apply**. Abort is available before application, including after approval. Each submission retains its immutable payload, context, decision and application history.

## Author and reviewer workflow

Open an Event or Command version and request its available lifecycle review. An active review reserves the version and blocks draft edits. The version links to its active attempt and recent history; Reviews supplies full-set filters and paging.

Inspect submitted JSON and use **Inspect schema** for the read-only ButterMorph viewer. An Event has one payload. A Command has request and optional reply together. Embedded definitions and metadata remain in the submitted snapshot after later rework.

Approval records a decision and leaves application pending. **Apply Publish** creates or reuses the matching immutable artifact and preserves the already assigned version number. Rejection or Abort restores the publication draft. Resubmission creates another review identity and retains previous attempts.

Deprecate starts from Deployed; Archive starts from Deprecated. Applying either retains the original artifact. Reviews does not create releases, distribute lifecycle changes or activate runtime nodes. Missing source metadata does not hide historical submissions; unavailable source navigation and mutation actions are suppressed.

## Application and API

Register `AddKnOwlControlPlaneApplication` and `AddKnOwlControlPlaneStorageEntityFramework` as before. `IContractReviewService` exposes request, guarded action, detail and catalog/history operations.

| Method | Path under `/api/v1/control-plane` | Purpose |
|---|---|---|
| POST | `/reviews/events/{versionId}` | Request with an operation value. |
| POST | `/reviews/commands/{versionId}` | Request one review covering request and reply. |
| GET | `/reviews/` | Filter by search, kind, versionId, decision, application and operation; page/pageSize are bounded. Payload documents are excluded from projections. |
| GET | `/reviews/{id}` | Read the exact submission, audit and result. |
| POST | `/reviews/{id}/actions` | Send revision, action (`approve`, `reject`, `abort`, `apply`) and optional reason. Stale actions return conflict. |

Use the host's configured enum JSON representation. Actors come from the host principal, never a body actor field. The unauthenticated sample labels its actions explicitly. Configure host authentication for named reviewers.

`KnOwlApiAuthorizationOptions.ReviewsReadPolicy` and `ReviewsWritePolicy` configure dedicated policies. Without them, global review read/action endpoints require both configured Event and Command policies; kind-specific requests inherit the corresponding write policy. The group fallback policy and existing Razor host authorization conventions still apply.

## Compatibility and storage

Generic promotion retains draft abandonment. Reviewed lifecycle changes require Reviews. Legacy artifact-build endpoints return an existing current-format artifact and reject new publication outside Apply; catalog retrieval retains legacy format support.

Existing InReview/Approved versions receive no invented decisions or actors. An explicit new publication request adopts them as a fresh pending submission with legacy provenance. Reject/Abort returns them to Draft. Existing published artifacts are not rewritten or given fictional approvals.

If older build endpoints already created a matching artifact while Approved, explicit Apply activates its publication metadata and records that recovery in the review's application note. Its identifier, payload, hash, original presentation metadata and creation time remain intact. Approval alone does not activate it. Unknown legacy publication metadata requires deliberate reconciliation.

Version revisions and active review identifiers provide durable reservation and optimistic concurrency. One transactional SaveChanges persists review, source state and optional artifact. Mongo requires a replica set and automatic transactions; disabled transactions are rejected. Mongo preparation explicitly enforces artifact identity/source and contract-version unique indexes.

## Shared Elysium rollout

1. Back up Athena using `C:\elysium\infrastructure\Backup-Athena.ps1`. Stop old CP writers before rollout; old binaries do not maintain revision tokens.
2. Apply additive SQL migration `20261216224953_AddContractReviews`. It creates ContractReviews and version concurrency/reservation fields without rewriting lifecycle history. Preserve Runtime's isolated schema/principal; see [shared Runtime storage](shared-runtime-storage.md).
3. Run `deployment/Initialize-ContractReviewsMongo.ps1 -Environment dev|qa`. It checks environment and primary, backfills only missing concurrency fields and prepares collections/indexes idempotently. Duplicate legacy identities require deliberate review if index creation refuses them; records are never deleted automatically.
4. Qualify both frameworks and actual providers. `tests/KnOwl.ReviewProviderChecks` takes a protected `KNOWL_REVIEW_CHECK_CONNECTION`, creates prefixed fixtures and never resets Athena. The feature runner supplies the environment without writing secrets to evidence.
5. `deployment/Publish-SharedQa.ps1` verifies qualification, package hashes and published assembly equality before starting loopback QA hosts. It preserves process records/logs and refuses partial publish reuse. Local QA sample authentication is disabled.

## Rollback and manual acceptance

Run `deployment/Stop-SharedQa.ps1 -CandidateVersion <version>` to stop only the recorded hosts, preserving databases, reviews, artifacts, schemas and evidence. Correct forward and restart the verified candidate as needed. A prior writer may return only after assessing direct lifecycle paths and active reservations. Do not run historical destructive Down migrations or restore all shared Athena over unrelated changes. Reviews Down refuses retained history or active reservations; schema removal requires audit export and coordinated retirement.

Technical qualification and manual acceptance are separate. Keep features/stories In Review until manual QA acceptance is recorded.
