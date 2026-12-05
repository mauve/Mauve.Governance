# FEAT-08: Template package and repository operations

## Status

**IMPLEMENTED** locally. The Templates package, build-generated catalogs,
independent Tool/bundle identity and typed repository operations pass portable
tests, package verification, reproducibility and isolated consumer checks.
Hosted publication of the new package is **PROTECTED/ENVIRONMENT-GATED**
and has not been observed.

## Capability

Version the template bundle independently of the Tool, generate its catalog
during build, and expose explicit repository operations rather than command strings.

## Context

The Templates assembly embeds the authored source tree. Its build-only source
generator derives the catalog and validates historical manifests. FEAT-02 owns reconciliation behavior;
FEAT-06 owns release integrity; FEAT-07 owns the unchanged public command grammar.

## Requirements

### FEAT-08-001 - Independent template package identity

`Mauve.Governance.Templates` MUST own all distributed templates. The Tool MUST
use an exact, reviewed Templates version, independently of its own package
version. Ownership manifests MUST identify the bundle and the Tool used to
render it; consumer tool manifests MUST pin that Tool version.

**Acceptance:** installation and update tests use distinct Tool/bundle versions,
including two Tools rendering the same bundle, and reject tampered metadata.

**Security:** runtime template downloads and floating dependency selection are
not permitted; rendering MUST preserve verifiable ownership.

### FEAT-08-002 - Generated bundle catalogs

The Templates build MUST generate sorted, typed paths, ownership kinds,
content hashes and historical catalogs from authored assets and versioned JSON
manifests. Catalog generation MUST reject malformed, duplicate or unsafe input.
Historical catalogs MUST retain the reviewed legacy hashes, schema and profiles.

**Acceptance:** generator tests cover valid generation, input additions/removals,
stable ordering, malformed history, unsafe paths and duplicate entries. Runtime
tests compare embedded resources and installed content with generated hashes.

**Security:** unsupported manifests and catalog/resource mismatches MUST fail
closed before repository changes.

### FEAT-08-003 - Typed repository operations

Enrollment, update and validation MUST have separate typed operation entry
points. Shared ownership, migration, path safety and reconciliation logic MUST
remain reusable without string-based operation dispatch. Existing CLI grammar,
diagnostics, exit behavior and unmanaged-file protections MUST be preserved.

**Acceptance:** repository operation and CLI process tests cover enrollment,
check/apply, validation, migrations, collision rejection and editable scaffolds.

**Security:** validation and preview MUST remain read-only; invalid input MUST
be rejected before applying a reconciliation plan.

### FEAT-08-004 - Independent-version release verification

The reviewed release package set MUST include Templates and verify its version
independently of the Tool/package-set version. Local-consumer and release smoke
checks MUST install the exact Tool and verify the corresponding template bundle.

**Acceptance:** package-verifier tests and distinct-version package smoke checks
reject missing Templates artifacts and incorrect versions.

**Security:** package publication MUST preserve the digest, provenance and
protected review boundaries owned by FEAT-06.

## Design

The Templates assembly exposes an internal catalog to its Tool friend assembly,
not a supported public library API.
A build-only source generator consumes AdditionalFiles and emits catalog code;
the authored files are embedded once in Templates. Committed historical JSON
manifests are migration inputs, not computed from today's templates.

The ownership manifest retains schema 2 with an optional `ToolVersion` field.
Legacy bundles lack this field and use their historically shared version;
new bundles require it. The field allows a Tool-only update to verify hashes
against the Tool that rendered the old bundle before writing the new pin.
Older Tools reject the newly versioned bundle rather than misinterpreting it.

`GovernanceVersion` defaults to 0.17.0 and `GovernanceTemplatesVersion` to
0.17.0. The Tool's dependency graph records the exact Templates identity;
the .NET tool archive carries that assembly for offline execution, without
embedding a second copy of its template resources in the Tool assembly.
The separate Templates nupkg is included in release verification and publication.

## Implementation Plan

Package and generator extraction, historical manifest migration, typed
operations, release wiring and managed-copy refresh accompany this promoted
document. Hosted publication remains recorded as a validation gap, not assumed
from local runs or test declarations.

## Metrics Impact

**Instruments:** none - packaging and operation decomposition add no runtime telemetry.

**Diagnostics:** `MGTPL001`

## Verification

`TemplateCatalogTests` covers generated catalog/resource agreement, malformed
history, unsafe/duplicate paths, placeholder declarations, input-set changes,
Tool-only version updates and the pre-split 0.16.0 migration.
`RepositorySetupTests` and `ReleaseUpdaterTests` exercise the typed operations
and their ownership/preview boundaries. `CliProcessTests` and
`tests/verify-local-consumer.sh` cover CLI/package behavior.
Local validation passed the 93-test TestResults suite, locked solution restore,
Release solution build, all 13 packages and symbols, independent-build package
reproducibility, local-consumer checks and release-updater/update-PR fixtures.
Both packaged Tool frameworks (`net10.0` and `net11.0`) installed from an
isolated feed and initialized, validated and previewed an unchanged consumer
with Tool 0.16.0 and Templates 0.17.0. Framework and example repository
validation also passed.
Hosted publication remains a separate, protected execution boundary; portable
tests do not establish that it succeeded.

## Diagrams

```mermaid
flowchart LR
    Sources[Authored templates and historical manifests] --> Build[Build generator]
    Build --> Templates[Mauve.Governance.Templates]
    Templates --> Tool[Exact-version Tool dependency]
    Tool --> Operations[Init / Update / Validate]
    Operations --> Repository[Consumer ownership manifest and files]
```
