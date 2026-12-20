# Shared Athena Runtime storage

Control Plane and Runtime historically map `RuntimeContractArtifacts` independently.
Their migration histories and data ownership must remain independent when both run
in one SQL database. Shared Elysium dev and QA each use the requested `Athena`
database, with Control Plane in `dbo` and Runtime in `knowl_runtime`.

## Rollout

1. Back up Athena with the area's `Backup-Athena.ps1 -Environment dev` (or `qa`).
   Verify SQL `RESTORE VERIFYONLY`, Mongo archive and recorded SHA256 results.
2. Run `deployment/Initialize-SharedRuntimeStorage.ps1 -Environment dev` (or `qa`).
   It validates the environment marker, creates the schema/principal idempotently,
   grants Runtime schema-local DDL/DML and denies access to `dbo`. The generated
   password is retained only in the area's ignored environment `.env` as
   `SQL_RUNTIME_PASSWORD`. Never place it in source, arguments, evidence or logs.
3. Configure the Runtime sample connection for `Athena` with SQL user
   `athena_runtime`, and `RuntimeStorage__Schema=knowl_runtime`. Keep the same
   setting for future artifacts and migration tooling. Do not use `athena` or `sa`.
4. Start the built Runtime artifact. Startup validates the SQL user's default schema
   before running migrations; EF history is explicitly scoped to `knowl_runtime`.
   Existing unqualified Runtime mappings resolve to that schema. The original
   migrations execute normally; no migration is falsely marked as applied.
5. Verify three Runtime migration rows, Runtime tables/indexes in `knowl_runtime`,
   unchanged Control Plane history and data in `dbo`, and Runtime CRUD/inspection.
   Repeat with the tested artifact in QA after dev qualification.

The schema is deployment isolation inside Athena, without an additional database,
container, network or volume. Existing single-application deployments retain their
default behavior when `RuntimeStorage:Schema` is omitted. A configured schema with
the wrong SQL user fails before migration execution. The restricted Runtime login
also blocks accidental fallback to Control Plane tables.

## Rollback

Stop the recorded Runtime process after verifying its command and artifact path.
Retain `knowl_runtime` tables, migration history and credentials for a deliberate
retry or previous verified Runtime artifact using the same schema configuration.
Control Plane and shared infrastructure continue running. Disable the Runtime SQL
login if retiring the deployment. Do not drop populated tables or run historical
Runtime `Down` migrations against `dbo`. Removing an unused schema requires first
checking its rows, references and feature context. A full Athena restore affects
both applications and requires coordinated downtime; it is not routine rollback.
