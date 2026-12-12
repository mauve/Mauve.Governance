# Package, consumer, and release procedures

`Directory.Build.props` versions the .NET Tool, libraries, analyzers and
framework adapters together. The current Tool/package-set version is `0.20.0`;
the Templates library overrides that default through its own
`GovernanceTemplatesVersion`, currently
`0.31.3`. The release tag follows the Tool version; the Templates package may
use a different version. The latest published Tool/package-set version is
`0.18.0`, with Templates `0.20.0`; Governance 0.20.0 and Templates 0.31.3 are
the versions prepared by this checkout. Mauve.Cli 1.1.0 is available on NuGet.org;
the committed locks identify the published package hashes. Version 0.18.0 and
its Templates 0.20.0 package are available on public GitHub Packages and
NuGet.org. The release workflow is opt-in and requires the configured release
variable, protected environment, feed identity and staging permissions before
it can run.

Do not bump `GovernanceTemplatesVersion` for ordinary template changes. Change
the template version only when preparing a release; keep related package
metadata and bundle history aligned as part of that release.

When developing template changes at the current version:

1. Validate the existing framework and example enrollments with the
   checkout-built Tool. Confirm their manifests use the same bundle and Tool
   versions. Before editing templates, generate and review a
   `src/Mauve.Governance.Templates/history/<version>.json` snapshot from those
   trusted manifests. Include the framework manifest's file paths and hashes,
   the example's `.config/dotnet-tools.json` entry, both supported profiles,
   the merge paths and `docs/governance.md` as a framework-managed path.
   The existing history files show the format. Never alter a published snapshot.
2. Edit the templates and build the Tool. Its updater authenticates the
   snapshot as well as the current catalog, allowing the enrolled checkout
   and example to update without changing the version. Run `repo update
   --apply` and `repo validate` for both. Never edit ownership manifests or
   customization bases by hand. Resolve unmanaged collisions explicitly.
3. If another development change follows before release, replace the
   unpublished current-version snapshot with the last validated bundle before
   editing again. Published historical snapshots remain immutable.

## Local package consumer check

Run the end-to-end fixture from the repository root:

```sh
bash tests/verify-local-consumer.sh
```

The script determines the Tool and Templates versions from MSBuild, packs
Governance packages locally, and creates an external scratch directory with
`mktemp -d` and a scoped cleanup trap. The consumer does not inherit this
repository's build properties or package management; a copy of `global.json`
preserves the SDK pin. It uses a NuGet configuration
that clears inherited feeds and maps all `Mauve.Governance.*` packages only
to the local feed; third-party dependencies may restore from NuGet.org. The
fixture copies the repository's exact `global.json` pin into each consumer,
uses consumer-local `Directory.Build.props` and a root `.editorconfig` to
avoid inheriting repository build settings, and isolates tool installation,
tool-manifest restore, test restore and package caches from the user's normal
tool/cache locations.

It exercises actual fresh C# MSTest projects against both `core` and
`core-requirements`: Tool installation, init preview and apply, validation,
the packaged test metadata analyzer, MSTest metadata adapter and TRX logger,
real metadata-bearing TRX import, source-only traceability generation,
no-op update check/apply and preservation of editable requirements and
ledger files. A separate intentionally invalid project requires missing
metadata and structured-logging analyzer diagnostics. This is synthetic
local package-consumer evidence, not acceptance by an actual product
consumer, a hosted workflow run, package publication, or protected branch
evidence. The first chosen product consumer still requires its own framework,
analyzer, diagnostics, evidence and required-gate review.

Tool installation uses the Tool version, while enrollment passes the
Templates version as `--bundle-version`.

The Tool, MSTest/NUnit/xUnit v3 metadata adapters and TRX logger target
`net10.0` and `net11.0`; xUnit v2 and the shared metadata/analyzer assemblies
target `netstandard2.0`. The Templates and Requirements libraries target
`net10.0`. The end-to-end local consumer check verifies MSTest consumers on
both `net10.0` and `net11.0`; no earlier consumer framework is verified.
This repository pins SDK `11.0.100`; the hosted workflows also install
SDK/runtime `10.0.404` for .NET 10 builds and test execution.

## Independent package reproducibility check

Run `bash tests/verify-package-reproducibility.sh` to build all 14 packages
and 14 symbol packages from two clean clones of the current commit at
different absolute paths, each with separate package, HTTP and CLI-home
caches. Optional Tool and Templates version arguments supply release versions,
in that order. The Templates version defaults to the `GovernanceTemplatesVersion`
MSBuild property.
An optional `MAUVE_CLI_FEED` directory can supply the exact reviewed CLI
packages; locked restore still requires their committed published content
hashes in each isolated cache. Locally rebuilt same-version packages are not
interchangeable with those published archives.
The script compares archive SHA-256 values and fails on any difference.
Its hash lists remain under `artifacts/package-reproducibility/` for
inspection. The clones and caches use a separate temporary directory outside
the repository, so source discovery does not include duplicate test sources.

Product CI retains the two hash lists as the `package-reproducibility`
artifact. The release workflow runs the same check with the tag-derived
version before publication. This tests repeatability on the selected runner,
not reproducibility across different operating systems or SDK versions.

## Using packages from a local feed

For first consumer work before publication, pack the Tool and its
Governance dependencies from the checkout as documented in
[`local consumer guide`](local-consumer.md). Configure NuGet package-source mapping so
`Mauve.Governance.*` can resolve only from the local feed, then install the
Tool at its release version and enroll with the Templates version as
`--bundle-version`. Third-party dependencies still require
an available package source. NuGet may use cached packages without applying
source mapping; set `NUGET_PACKAGES` to a fresh directory or configure a new
`globalPackagesFolder` in the same NuGet config. Never rely on a same-version
package that may exist in the user's global cache.

For a selected .NET 10 consumer, reference `Mauve.Governance.Testing.MSTest`
and `Mauve.Governance.Testing.Analyzers` in its test project, plus
`Mauve.Governance.Testing.TrxLogger` for metadata-bearing TRX. Add
`Mauve.Governance.Logging.Analyzers` where structured logging diagnostics
are wanted. Run a real `dotnet test --logger governance-trx` and import the
emitted TRX using `governance evidence test import`. Run
`governance evidence source generate`
separately for source-only declaration traceability. The generated index
never substitutes for executed test metadata and outcomes.

## Tagged publication and staging

The tag-triggered `.github/workflows/release.yml` builds and verifies the
complete 14-package set, including the separately versioned
`Mauve.Governance.Templates` library and the new `Mauve.Governance.Build`
package, records dependency and vulnerability
inventories, checksums and build-provenance attestations, then publishes
package archives to GitHub Packages and stages them on NuGet.org in the
`mauve-governance-VERSION` group. It does not publish directly to the public
NuGet feed. NuGet staged publishing is a private review checkpoint, not a
package restore source; NuGet's staging command also stages a matching
sibling `.snupkg` with its `.nupkg`. GitHub Packages receives the primary
archives without symbol uploads; symbols remain in the release bundle.
The 0.15.0 GitHub packages are public, not a private feed. GitHub Packages
requires authentication to restore them even when public. The 0.15.0 release
bundle's `privateFeed` field names this public feed; future bundles use
`githubFeed` instead.

The package verifier uses the CLI version as a fallback and permits a
manifest rule to specify a package-specific version. Release evidence reads
those same per-package versions. The Tool package's `deps.json` pins the
Templates assembly version and the package verifier checks that exact pin;
the PackAsTool package embeds the Templates DLL rather than expressing it as
a Tool nuspec dependency.

The `maintainer release evidence` Tool command reads the package manifest and
the `dotnet package list` dependency and vulnerability JSON reports. It
rejects reported vulnerabilities and missing release-package license
expressions, then writes a license inventory and SPDX SBOM. The inventory
includes resolved dependencies; SBOM dependency links currently cover release
package dependencies whose declared versions exactly match an inventoried
package. Missing links do not establish that a dependency is absent.

Before enabling `RELEASE_HOSTED_ENABLED`, configure:

- GitHub Packages with owner `mauve`, and Actions `packages:write` permission.
- A `nuget-staging` Actions environment with required reviewers and deployment
  limited to release tags.
- A NuGet Trusted Publishing policy owned by `mauvezero`, scoped to this
  repository and `release.yml`, with the same environment and staging-only
  permission for the Governance package IDs. The workflow obtains a
  short-lived staging credential through `NuGet/login`; do not store or
  configure a long-lived NuGet API key.
- Artifact attestations and draft-release permissions for the repository.

Prepare a release by moving the appropriate `Unreleased` entries in
`CHANGELOG.md` to one dated `## [VERSION] - YYYY-MM-DD` section, merging the
reviewed commit to `main`, and pushing an annotated `vVERSION` tag. The Tool
requires the tag to point at the checked-out commit, be annotated and be on
`main`; it also requires exactly one nonempty, dated matching changelog
section. The release workflow derives the Tool package version from that tag
and uses the `templates_version` workflow-dispatch input when supplied,
otherwise the `GovernanceTemplatesVersion` project property. It passes both
versions through restore, build and pack, and verifies each package against
its own manifest version. The Tool package version remains the tag version.
The workflow fails closed if the package manifest does not describe exactly
14 packages.
It fixes package repository-branch metadata to `refs/heads/main` after
checking that the tagged commit is on main, so packaging the same source
from a detached checkout does not change archive hashes.

Review the artifact bundle, provenance and package contents. Check every
package's NuGet staging validation status, and verify all versions in the
GitHub feed. An authorized maintainer must explicitly promote the staging
group on NuGet.org. Group promotion is not atomic; confirm all packages are
public and restorable before publishing the draft GitHub Release. If either
feed operation is partial or fails, stop and inspect its state before retrying;
do not bypass staging or reuse an already-published version.

The [0.15.0 hosted release run](https://github.com/mauve/Mauve.Governance/actions/runs/47070160460)
uploaded all 12 packages and symbols to NuGet staging and published the 12
primary packages to GitHub Packages. A maintainer reported successful
validation and promotion. All 12 public NuGet packages restored from a fresh
cache, their repository signatures verified, and their unsigned payloads
matched the release bundle. A hosted consumer restore remains unverified.
The 0.15.0 bundle did not retain product TRX reports; its traceability index
is source-only and must not be presented as executed test evidence. The
[0.15.0 release](https://github.com/mauve/Mauve.Governance/releases/tag/v0.15.0)
also includes separately labeled, redacted retrospective local test reports.
Those are not the original hosted release run and have no build-provenance
attestation.

Future bundles retain the six core product-suite TRX files, the Tool's merged
test-evidence report, a per-ledger-requirement observation report and the
validation ledger. Unobserved and skipped-only requirements remain
`NotObserved`; ledger entries can also describe fixtures. Framework fixture,
AOT and other process checks are separate from the core product TRX report.

The external policy job is disabled unless the Actions variable
`GOVERNANCE_HOSTED_ENABLED` is exactly `true`. Update PR automation is
disabled unless `GOVERNANCE_RELEASE_UPDATES_ENABLED` is exactly `true`.
Neither opt-in substitutes for the published packages and other prerequisites.
GitHub App update PR automation is also deferred. It requires a trusted
published release with verifiable package
digests, a consumer-installed App with Contents and Pull requests write
permissions, and a successful hosted update review. Do not create or
advertise scheduled updates as working before those prerequisites and a
real hosted run are observed. Local `update --check` and `update --apply`
are local reconciliation only; neither opens a PR.

`governance repo validate` checks the current managed-file integrity and present
feature-document/source/ledger declarations. It is not complete policy
validation, an analyzer build gate, an observed test-results import, or a
release-readiness verdict. The editable validation ledger and automated
TRX report remain separate evidence inputs; `governance evidence matrix`
merges them with manual and automated-procedure observations. It is
report-only by default; the release workflow selects `--verify` to require
passed or validly waived cells for every configured target. It retains its target catalog, raw
TRX, procedure observations, source index and matrix; a workflow definition
is not itself proof of a hosted run.
