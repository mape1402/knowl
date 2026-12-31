# Private source verification

EC-525 keeps the main, PR, manual and reusable verification paths on the same
source-input contract. Production verification reads the existing private feed
with the caller's ephemeral read-only `GITHUB_TOKEN`; no archive staging,
temporary dependency rebuild or public-package substitution qualifies that access.

## Retained inputs

| Family | Original private version | Outputs | Original qualified artifact | Original consumer artifact |
| --- | --- | ---: | ---: | ---: |
| Zoorce | `0.0.0-build.52677603633.1` | 13 | 18211460061 | 18210881092 |
| WolfAuth | `0.0.0-build.52847958632.1` | 4 | 18280228794 | 18281301210 |
| ButterMorph | `0.0.0-build.52780681573.1` | 9 | 18253342499 | 18254485490 |

The files `eng/zoorce-source.json`, `eng/wolfauth-source.json` and
`eng/buttermorph-source.json` retain exact source/publisher/state identities,
original manifests, archive hashes and matching successful private-consumer
records. The optional provider manifests and original consumer ZIPs were read
and verified; no dependency package was rebuilt or republished for this repair.

These are available retained inputs, not instructions to change source references.
The current baseline's public WolfAuth1.0.0 and ButterMorph2.1.6 declarations stay
public. The optional private path activates only when the actual evaluated source
already declares the corresponding retained private version. An unknown private
publisher, an unregistered provider ID or mixed public/private declarations in
one selected provider family fails before restore. Existing lower-bound source
declarations are preserved, but their actual resolution must match the exact
approved private archive; a higher public version cannot substitute.

This addresses the source-input failures recorded on EC-525: WolfAuth's missing
private path in native52899482004 causes NU1603/public1.0.0 substitution followed
by missing APIs; ButterMorph's native52923837577 fails NU1102 because its original
private versions are absent from the two configured sources. Neither failure
establishes a new provider-package HTTP403 or authorizes broader access grants.

## Verification sequence

1. Keep the existing focused provider input and its strict public advisory checks.
   It remains independent of the complete solution's private shell dependency.
2. Generate the real complete SDK restore graph using the same source/version
   properties as restore. Compare its projects against the explicit source
   inventory and preserve every evaluated project/framework pair.
3. Select optional providers from actual package references, using only the
   registered original manifests. Add their exact package IDs to a temporary
   private mapping; the public source keeps its general external-dependency
   rule. The configuration contains no credentials and changes no version,
   project, public marker or package bytes.
4. Restore and perform locked restore with that same configuration. Preserve
   the original thirteen-package Zoorce verification and shell closure.
5. Before build, compare the actual provider archives to retained SHA256 hashes,
   their SHA512 values to assets and lockfiles, all target/RID graphs to exact
   package versions, and direct private references to their complete closures.
   Compare the restored project/framework/source scope to the original evaluated
   input. Changed sources or stale configuration/input plans fail verification.
6. Retain the unchanged full advisory/inventory audit, build, analyzers, JavaScript
   and complete supported-framework C# tests, including the original SQL cases.

The source graph, credential-free mapping, input plan and successful archive/lock
receipt live under `artifacts/security/`. Input plans are not success receipts.
Every restore clears previous success records first; a failed restore or locked
restore cannot retain an earlier passing dependency receipt.

## Access and acceptance

Existing native52818427713 fails Zoorce restore with NU1301/403 despite caller
Contents:read and Packages:read. Owner operation ELYS-92 must grant
`mape1402/knowl` Read Actions on the twelve existing UI packages named there.
Keep their bytes, versions and visibility unchanged. This source repair grants
no package access, requests no repository invitation and supplies no alternate
credentials. Additional provider read denials must be evidenced if actually
observed; the missing-input failures above are not invented access denials.

Local compatibility uses original authorized archives and public advisory data.
It does not prove the consuming repository's hosted token access. Retain the
distinction between the whole-source test result, the bounded multi-library SDK
consumer and actual hosted CI. Do not repeat an unchanged denied native run.
After the real owner change, qualify the then-current source once, then obtain
independent exact-head review, author rebase and fresh successful main evidence.
Registry activation and immutable private publication remain separately gated.

The controller's explicit stable-dependency override contract remains intact.
Stable verification cannot introduce a private optional provider. This helper
provides no release-branch acceptance, publication authority or human UAT record.

Rollback restores the prior reviewed source/verification module and exact
dependency pins through the normal reviewed path. Preserve private package
history, archive receipts and active shared infrastructure; do not delete or
replace an existing package version.
