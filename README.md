# Mauve.Governance

Mauve.Governance has its own canonical
[Governance Policy](docs/governance.md). Its earliest requirements
were informed by Mauve.Fleet's repository-governance work; Fleet's feature
identifiers and appliance rules are not the framework's policy.
Features and proposed requirements in this repository use the
[`docs/Requirements/` lifecycle](docs/Requirements/README.md), which is
also the recommended layout for consumers.
The framework is under construction; a rule is not enforced until its
validator or analyzer is implemented and made a required consumer gate.

## Ownership boundaries

The policy calls for versioned profiles, pinned checks,
test-to-feature traceability, truthful evidence and reviewable repository
updates. Fleet-specific BAM, appliance, Azure, kernel, product-root, diagnostic
and performance settings belong in an optional consumer profile; they are
not universal framework defaults. No Fleet project is a build dependency.
The [historical extraction matrix](docs/EXTRACTION.md) maps Fleet's source
requirements to portable mechanisms and consumer-owned choices.
The [profile reference](docs/profiles.md) documents the supported `core`
and `core-requirements` profiles and distinguishes proposed extensions
from selectable profiles.
The [bootstrap guide](docs/bootstrap.md) covers new repositories, known
older manifests, unmanaged collisions and update enrollment.
The [release guide](docs/release.md) explains package distribution and
the consumer-side update prerequisites.
Consumer-distributed governance documents, skills, agents, workflows and
the pinned tool manifest are authored once in `src/Mauve.Governance.Templates/templates/`
and embedded in `Mauve.Governance.Templates`. The Tool carries that exact
reviewed dependency; Templates is currently 0.18.0 and the independently
versioned Tool is 0.17.0.
The canonical policy is authored in
`src/Mauve.Governance.Templates/templates/docs/governance.md`; the Tool installs `docs/governance.md`
here and in consumers. The root README and feature documents remain
authored here, not copied from those templates.
This repository uses NuGet Central Package Management through
`Directory.Packages.props` and committed package lock files; .NET consumers
should adopt the same convention for reviewable version changes.
The [Governance workflow](.github/workflows/governance.yml) and related
workflow definitions are not evidence of a hosted consumer run. Main requires
the GitHub Actions `governance` and `managed-assets` checks on up-to-date PRs,
including for administrators; approval count is zero for this single-maintainer
repository. Local build, test and validation commands are available; full
policy enforcement is not implemented. See the
[local consumer check](docs/release.md#local-package-consumer-check).

Reusable libraries include `Mauve.Governance.TestResults` for TRX-only
test-run evidence and `Mauve.Governance.Requirements` for bounded
feature-document validation. `Mauve.Governance.Testing.Analyzers` checks
test metadata; the separate `Mauve.Governance.Logging.Analyzers` package
checks structured Microsoft.Extensions.Logging calls. Consumers install
only the analyzer packages they need and require a project build to enforce
their diagnostics; the managed `.editorconfig` alone does not run them.
`Mauve.Governance.Tool` is the sole .NET tool. Its declarative command tree
groups consumer operations under `repo` and `evidence`, and maintainer-only
release operations under `maintainer`.
The Tool targets `net10.0` and `net11.0`; local `update` reconciles files only,
and hosted update PR automation remains deferred. **`validate` checks managed-file
integrity and basic feature
document structure when `docs/Requirements/` exists**, not the full
Mauve.Governance Policy. A full policy validator, verified hosted update
automation remain planned; framework PR gates do not establish consumer readiness.

The current source version is 0.17.0 and is not published yet; the latest
published 0.15.0 package does not provide this command tree. Once Governance
0.17.0 is published, install the Tool with:

```sh
dotnet tool install --global Mauve.Governance.Tool --version 0.17.0
governance --help-tree
```

GitHub Packages requires an authenticated package source. Its generic
`dotnet add package` instruction is for library references, not this Tool.

To enroll an existing directory, use
`governance repo init <path> --profile core --bundle-version 0.18.0`
(or add `--check` to preview). This installs a version-pinned
`.config/dotnet-tools.json`, managed governance workflows, repo-local skills and custom agents and governance
documentation, including a [consumer-facing policy copy](governance.md),
recording their ownership
in `.mauve-governance/manifest.json`. The external hosted policy job is
disabled unless `GOVERNANCE_HOSTED_ENABLED` is exactly `true`; update PR
automation is disabled unless `GOVERNANCE_RELEASE_UPDATES_ENABLED` is exactly
`true`. Neither opt-in removes the trusted package, release and App
prerequisites. `governance repo update <path> --check`
reports drift; `--apply` changes managed files locally for review in a PR.
The copied policy and governance documentation link to the
[original policy source](src/Mauve.Governance.Templates/templates/docs/governance.md) and explicitly say not to edit
managed copies; consumer-specific guidance belongs in separate files.
Known 0.2.0 through 0.17.0 manifests migrate; unmanaged collisions block
migration and are never adopted implicitly. Hosted update runs remain
unverified. The
[`Mauve.Governance.MSTest.Example`](examples/Mauve.Governance.MSTest.Example/)
directory demonstrates repository-local copied agent and skill assets; it
is not a substitute for full policy validation. The managed workflow checks owned files, present feature documents and
declared source/ledger methods; this describes intended workflow behavior,
not observed hosted consumer evidence. It does not import observed test-run
evidence.

Run `bash tests/verify-local-consumer.sh` for an isolated local-feed
end-to-end consumer check. It exercises freshly created MSTest consumers,
copies the SDK pin, prevents inherited build/editor settings, restores the
pinned tool manifest, uses packaged analyzers/adapters/logger, imports
metadata-bearing TRX, generates source-only traceability, checks both
profiles, no-op update behavior and editable-file preservation. This
synthetic local check is not acceptance from an actual
product consumer or proof of a hosted workflow. The Tool package carries
`net10.0` and `net11.0` assets; the local consumer fixture exercises MSTest
metadata and TRX on `net10.0`. The two analyzers target
`netstandard2.0`.

The source checkout requires the SDK pinned in `global.json` (`11.0.100`).
Use the per-project runner commands in the Governance workflow rather than
unfiltered solution-wide `dotnet test`: the solution includes an intentional
failure fixture, and xUnit v3 uses its standalone runner for normal tests
and VSTest for metadata-bearing TRX.

`governance evidence source generate <path> <trace.json>` creates a
[source-only traceability index](docs/traceability.md);
`--check` compares it with a previously generated file for repositories
that choose to keep one. Local generation is available to consumers;
hosted generation artifacts are not treated as verified until the relevant
workflow is explicitly enabled and observed. This is **not** runner
discovery or observed coverage.
The index omits source line numbers so comment-only edits do not alter it;
the linked guide shows local and CI workflows with examples.

## Tool option reference

Run `governance --help` for the groups and
`governance <group> <command> --help` for command arguments and options.
Primary operands are positional; paths are relative to the current working
directory unless absolute. The old flat command names are not aliases.

| Command | Syntax | Purpose |
| --- | --- | --- |
| `repo init` | `<root> --profile <name> --bundle-version <version> [--check]` | Enroll a repository in `core` or `core-requirements`. |
| `repo update` | `<root> (--check \| --apply)` | Check or reconcile manifest-owned files. |
| `repo validate` | `<root> [--strict-planned] [--language-version <version>] [--define <symbol>...]` | Check managed-file integrity and selected policy. |
| `repo doctor` | `<root> [--language-version <version>] [--define <symbol>...]` | Report enforced and unavailable capabilities. |
| `repo upgrade` | `<root>` | Prepare a managed-file update from the trusted release; workflow use requires `GITHUB_OUTPUT`. |
| `evidence source generate` | `<root> <output> [--check] [--language-version <version>] [--define <symbol>...]` | Generate source-only test traceability. |
| `evidence test import` | `<trx>... --validation-target <id> --output <report> [--input <report>]` | Import metadata-bearing TRX runs for one target. |
| `evidence matrix` | `<root> --output <report> [--automated <report>] [--manual <report>] [--procedure <report>] [--verify]` | Merge target-scoped evidence; optionally verify passed or waived cells. |
| `maintainer release notes` | `<root> <tag> [--changelog <path>] [--output <path>]` | Validate a tag and extract its changelog section. |
| `maintainer release evidence` | `<directory> --cache <path> --manifest <path> --version <version> --name <name> --repository <url>` | Create release license and SPDX evidence. |
| `maintainer packages verify` | `<directory> <version> <manifest>` | Verify a package set against its manifest. |

## Test-run evidence contract

Run evidence comes exclusively from metadata included in each TRX file.
Each executed result requires exactly one `Feature` property and optionally
multiple distinct `Requirement` properties with matching identifiers. The
initial grammar accepts `FEAT-` followed by a bounded ASCII letter/digit
identifier (with internal `-`, `_` or `.`), and requirement IDs extend
the owning feature plus a similarly bounded suffix; fixed-width Fleet
numbering is not imposed on other consumers. The source traceability index cannot substitute
for missing run metadata.
Stock TRX loggers omit traits and test properties. The packable
[`Mauve.Governance.Testing.TrxLogger`](src/Mauve.Governance.Testing.TrxLogger/README.md)
reads runner traits without looking up source, emitting real TRX usable by
`evidence test import` for MSTest, xUnit v2/v3 and NUnit. The four-framework
[fixture script](tests/verify-trx-metadata.sh) verifies the observed mapping;
xUnit v3 uses its VSTest adapter for logger loading.
The [target-specific runner guide](docs/testing-adapters.md#running-tests-for-a-validation-target)
shows each framework's commands and explains how to include unannotated tests.
An [outcome fixture](tests/verify-trx-outcomes.sh) separately verifies real
parameterized pass/fail, skipped and repeated runs for all four frameworks.
Skipped and NotExecuted outcomes are recorded but do not contribute to a
feature verdict. Reports retain runs and test outcomes to permit reviewable
incremental merging.

| Observed outcomes | Verdict |
| --- | --- |
| Only skipped or NotExecuted | NotObserved |
| Passed (with any neutral outcomes) | Passed |
| Failed, or Failed and Other | Failed |
| Other, or Passed and Other | Indeterminate |
| Passed and Failed (with or without Other) | Mixed |

The report combines outcome evidence at test, requirement and feature levels.
Re-importing byte-identical TRX content is idempotent. Different runs remain
separate evidence; a displayed verdict never erases a failed observation.
