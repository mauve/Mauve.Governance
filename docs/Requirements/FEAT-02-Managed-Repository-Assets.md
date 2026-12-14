# FEAT-02: Managed repository assets and feature documents

## Status

**PARTIAL**. The single .NET tool can bootstrap managed skill/agent/doc
assets, a pinned local tool manifest, copied Markdown files that link to
the canonical policy and warn against direct edits, read-only validation and scheduled
update-PR workflows, reconcile owned files locally, migrate the known
0.2.0-0.16.0 manifests, and validate
the basic active/planned document structure. Local consumers install the
Tool from an isolated locally packed feed. Mauve.Cli 1.1.0 is not yet
published, so current-source restores require a local verified feed.
Hosted consumer validation is explicitly disabled until
`GOVERNANCE_HOSTED_ENABLED=true` and the pinned Tool is available on an
approved feed. The framework's policy workflow builds from source.
The update workflow additionally requires
`GOVERNANCE_RELEASE_UPDATES_ENABLED=true`, a published trusted release
and configured GitHub App; it has not run in hosted CI.
Explicit adoption and complete profile-driven policy validation remain planned.

## Capability

Give consumers reviewable repo-local assets and preserve ownership when a
bundle is updated, without clobbering consumer-authored files.

## Context

The owning manifest records bundle version, managed paths and content
digests. Asset edits may be replaced only through an explicit local update
and reviewed change. A repository without a workflow cannot self-update.

## Requirements

### FEAT-02-001 - Manifest-owned asset reconciliation

Bootstrap MUST reject unmanaged path collisions; updates MUST replace only
manifest-owned files and MUST reject a tampered manifest. An edited exact-managed
file MAY be replaced in a reviewed update. Enrollment MUST specify the
supported profile and bundle version; a known older manifest MAY migrate
without taking ownership of pre-existing unlisted paths.
Validation diagnostics for managed-file or manifest drift MUST identify
every relative path that requires reconciliation.
Check mode MUST identify drifted manifest-owned paths and MUST preserve all
consumer text without applying reconciliation writes. Applying an update MUST
be explicit authorization to replace exact-managed drift or migrate an
historical exact-managed path to a consumer-owned scaffold.
Distributed assets MUST originate from one `src/Mauve.Governance.Templates/templates/`
source tree embedded by Templates and consumed by the Tool. Independent
package versions and generated catalog contracts are owned by FEAT-08.
The canonical framework policy MUST have one maintained source under
`src/Mauve.Governance.Templates/templates/`. The framework repository MUST
manage its `docs/governance.md` copy from that source. Consumer bundles MUST
install `governance.md` as the single policy entry point and MUST omit the
framework-only copy at `docs/governance.md`. Migration MUST retire an unchanged
previously managed consumer copy and reject modified or ambiguous content
without deleting it. Check mode MUST preserve that copy and its ownership
manifest; applying the update MUST remove both the unchanged copy and its
manifest entry. Feature specifications MUST remain authored rather than copied.
Manifests MUST be stable, two-space-indented JSON.

**Acceptance:** fixture tests cover clean consumer init without a second policy
copy, framework checkout installation of the canonical copy, no-op update,
edited owned files, unmanaged collisions, pinned tool/workflow assets, a linked
managed policy document whose edits are replaced, legacy policy migration in
read-only check and applying modes, unsupported profile/version, unknown
manifest fields and invalid hashes.
Repository validation diagnostics name each changed managed path and manifest.

The framework repository MUST build and run the Tool from its checkout rather
than pin a packaged Tool. An explicit checkout-tool update MUST remove only an
unchanged owned tool manifest, preserve this selection on later updates and
require the Tool project to exist. Consumer enrollment MUST continue to pin
the packaged Tool by default.

Hosted updates MUST bootstrap a digest-verified released Tool outside the
checkout before applying changes. That new process MUST own manifest reading,
staging and outputs so an old parser cannot resume after a schema migration.
Existing workflows without this bootstrap MUST receive a documented one-time
migration using a separately trusted new Tool.

**Security:** a pre-existing consumer file cannot silently become owned by
the framework.

### FEAT-02-002 - Feature-document lifecycle

Repositories using `docs/Requirements/` MUST keep active features separate
from `Planned/` drafts. Active documents MUST have ordered sections and
requirement acceptance/security lines. Planned requirements MUST have a
distinct ID and an explicit PLANNED marker; they are not passing evidence.
Metrics declarations MUST distinguish instrument names from tags and
descriptions, accept multiline values, and identify duplicate instruments
with their source locations.
The lifecycle validator MUST be available as a reusable library independent
of the CLI. Markdown inside code blocks MUST NOT supply section headings
or required evidence fields.
A public parser MUST read a single UTF-8 feature document from a stream
without closing it. The parser MUST return feature identity, section content
and requirement declarations, including evidence statements and labeled
metrics values, and MUST reject invalid or duplicate IDs.
The parser MUST bound document input and MUST support non-seekable streams.
Parsing a single document MUST NOT be presented as repository validation.
Enrollment MUST scaffold an editable `docs/Requirements/FEATURE_TEMPLATE.md`
starter when absent and MUST preserve consumer edits on updates.

**Acceptance:** validator tests reject duplicate active/planned IDs, missing
Security lines and missing planned status; metrics tests cover inline and
multiline declarations, tags, duplicates and source locations. Repository
setup tests verify the feature starter is scaffolded without becoming
manifest-owned and survives updates. Parser tests cover document headings,
content, identifiers, stream ownership, non-seekable input, invalid UTF-8
and input limits.

**Security:** unverified designs cannot appear as implemented coverage.

### FEAT-02-004 - Consumer customization and upstream merging

The catalog MUST explicitly mark each asset as exact-managed, merge-customizable,
merge-customizable with a declared companion, or create-once scaffold.
Consumers MAY directly edit customizable targets without registration or
record commands. `style-guide.md` MUST support inline edits. `.editorconfig`
MUST be a consumer-owned scaffold, created when missing and preserved by
updates. `.globalconfig` MUST be exact-managed and contain the required
Governance analyzer severity baseline. Matching `.editorconfig` settings take
precedence, but MUST NOT lower required Governance diagnostic severities.

The manifest MUST retain an authenticated, bounded UTF-8 upstream base for
each customizable target. Updates MUST merge that base, current consumer text
and new upstream text, preserving non-overlapping edits. Missing, tampered or
unrecoverable old bases MUST fail closed. Legacy unmodified targets MAY migrate
without historical text; modified targets MUST NOT use guessed bases.
Retiring or restricting a customized target MUST require consumer reconciliation.
All conflicts MUST be detected before repository writes. Check and validation
MUST remain read-only. Application MUST detect changed planning inputs and
roll back completed writes on handled I/O failures, explicitly reporting any
rollback failure. Process termination and power loss are not covered by rollback.

Conflict export MUST use a new caller-selected directory outside the repository.
Resolutions MUST bind to the current path/base/local/upstream inputs and pass
the same invariant checks as automatic merges. Unknown or stale resolutions
MUST fail. No conflict markers MAY be written to targets.
Configuration checks MUST reject explicit reductions of required MGTEST/MGLOG
severities in bounded scanned EditorConfig inputs. The style guide MUST retain
its policy-authority boundary. Structural validation MUST NOT be described as
complete semantic prose or compiler-configuration enforcement.
An installed update agent SHOULD help resolve conflicts from all three inputs,
preserve consumer intent and upstream obligations, validate, and propose reviewable
changes rather than write directly to the default branch.

**Acceptance:** customization tests cover local edits, non-overlapping and
conflicting upstream changes, legacy migration, tampered/missing bases, unsafe
paths, stale resolutions, no partial writes on conflict, changed planning
inputs, rollback, scaffold preservation, exact-managed analyzer settings and
known invariant failures. Packaged consumers exercise `.editorconfig` edits,
managed `.globalconfig` and no-op follow-up updates.

**Security:** customization MUST NOT permit editing exact-managed policy,
workflow, agent or executable assets or weakening mandatory Governance rules.
Conflict artifacts contain repository text and MUST receive repository-appropriate
access controls and retention.

## Metrics Impact

**Instruments:** none - no runtime instruments are added.

No runtime instruments are added. The tool emits bounded validation counts,
not runtime telemetry.

## Verification

`RepositorySetupTests` and `TemplateCatalogTests` check managed ownership,
legacy policy migration in check/apply modes, pre-split 0.16.0 and earlier
migration, and the `core-requirements` profile's required consumer-owned
lifecycle directory. `Mauve.Governance.Requirements` tests exercise real
Markdown blocks, bounded reading and NativeAOT publication. Packaged tools
validate this repository and the example consumer from a local feed;
Tool-owned release-updater fixtures verify digest rejection, owned-path
staging and retired-script migration. The example consumer pins a packaged
Tool; the framework repository builds its own checkout.
`tests/verify-local-consumer.sh` installs and restores that Tool from an
isolated local feed outside this repository's build-property inheritance,
checks both profiles and verifies no-op updates preserve editable documents.
The self-hosted Governance workflow runs this suite and the `validate`
command. The bundled consumer workflows have not been observed in hosted CI;
release publication, update-PR creation and branch protection remain unverified.

## Diagrams

This file-copy and document-validation boundary is direct enough that a
diagram would repeat the manifest-to-managed-path relation without adding
reviewable information.
