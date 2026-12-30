# Changelog

All notable changes to Mauve.Governance are documented here. The format is
based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [0.23.0] - 2026-12-30

### Added

- Add Copilot skills for PR feedback iteration, change impact, validation gaps,
  gate diagnosis and release evidence, plus framework template maintenance.

### Fixed

- Include release-notes build assets in multi-targeted outer NuGet pack builds.

### Changed

- Release the Templates bundle as `0.34.0`.

## [0.22.0] - 2026-12-14

### Added

- Support escaped `MauveGovernanceNuspecReleaseNotes` substitution properties
  for custom nuspec packaging without changing existing nuspec properties.
- Support runner-generated TRX with test details and governance metadata from
  MTP and NativeAOT without requiring the VSTest-only governance logger.
- Add managed and opt-in NativeAOT MTP TRX integration tests.
- Add a test-metadata migration analyzer and code fix, combined requirement
  links, and diagnostics for unknown requirements and invalid inventories.
- Share feature-document parsing between requirement validation and test
  metadata analysis.
- Expose a bounded, stream-based feature-document parser in the Requirements
  package, including section content, requirement evidence, and metric values.

### Fixed

- Honor whitespace-only explicit release notes for custom nuspec packaging
  without reading the changelog.
- Identify drifted managed paths in read-only update checks and preserve
  consumer `.editorconfig` edits when migrating historical ownership.
- Include every validation matrix cell status in the console summary.
- Identify every missing requirement and validation-target combination in
  target-aware validation diagnostics.
- Exclude statements outside requirement headings and commented-out HTML
  metrics from parsed feature-document evidence.
- Reject overlong feature and requirement identifiers consistently in
  analyzer inventories and document validation.
- Attest the top-level release assets without recursively including test
  fixture files that reuse artifact names.

### Changed

- Release the Templates bundle as `0.33.0`, including the managed analyzer
  settings for unknown requirements and invalid inventories.
- Explain the end-to-end testing and validation workflow, including ledger
  methods and separate manual and automated procedure evidence.
- Clarify TRX import terminology in documentation and diagnostics.
- Make the Requirements library available to .NET Standard 2.0 consumers and
  use it directly in the test metadata analyzer and code fix.

## [0.21.0] - 2026-12-12

### Changed

- Define simple-English and BCP 14 writing guidance for feature documents and
  policy extensions, and distribute dedicated extension-policy review guidance.
- Review package version bumps as release preparation and check that release
  changelog entries move from `Unreleased` into the dated release section.
- Link review instructions to their policy sections and preserve pre-change
  same-version enrollment migration.
- Strengthen migration tests with verified historical files and complete
  managed-path diagnostics.
- Make `.globalconfig` the managed Governance analyzer baseline and scaffold
  `.editorconfig` as consumer-owned configuration for IDE quick-fixes.
- Explain in both config files where edits belong and how Governance updates
  preserve or replace them.
- Document that the Templates version changes only when preparing a release.
- Authenticate a reviewed same-version development snapshot for local updates
  and reject unmanaged `.globalconfig` collisions during migration.
- Avoid duplicate global analyzer keys in the nested MSTest example.
- Keep the canonical policy authored in Templates and the framework-only
  `docs/governance.md` copy out of consumer bundles; safely retire unchanged
  legacy copies while retaining `governance.md` as the consumer entry point.
  Document manual migration of policy links in existing create-once scaffolds.
- Add a reusable MSBuild build asset that derives package release notes from the
  current `CHANGELOG.md` section with a same-minor default and a configurable
  release-window count.

## [0.20.0] - 2026-12-11

### Added

- Support repeatable feature metadata and explicitly paired feature/requirement
  links across source traceability and observed test evidence.
- Recognize the MSTest global using supplied by supported package references.
- Parse multiline Metrics Impact instrument lists and report duplicate names
  with their source locations; retain planned requirement links without
  counting them as active matrix coverage.

### Changed

- Prepare package metadata, release and local-consumer guidance for Tool 0.20.0
  and Templates 0.31.3; align the Templates dependency lock.
- Match paired requirement metadata in the real-runner filter verification.
- Tighten metrics, evidence ownership, feature inventory and source-diff
  validation; align distributed guidance with multi-feature metadata.

## [0.19.0] - 2026-12-11

### Added

- Add inline customization of `.editorconfig` and `style-guide.md`, authenticated
  upstream base snapshots, three-way updates and input-bound conflict resolutions.
- Scaffold a consumer-owned `.globalconfig` and distribute an update-resolution
  agent; preserve exact-managed policy and workflow protections.
- Add a managed feature-document authoring agent with plain-English,
  normative-requirement and lifecycle guidance.
- Add a feature-document title API and a grouped Markdown diff command for
  source-only test declaration indexes.
- Add `governance --version` and `governance version --require` to report and
  check the Tool package version.
- Add an editable feature-document starter scaffold with planning prompts.
- Add .NET 11 assets for MSTest, NUnit, xUnit v3 and the Governance TRX logger.
- Preserve assembly-cleanup failures as separate run issues instead of
  duplicate test outcomes in metadata-bearing TRX and evidence reports.

### Changed

- Accept UTF-8 BOMs in configuration parsing without changing stored text or
  allowing hidden diagnostic reductions; permit ordinary formatting customization
  while retaining root and required Governance severity checks.
- Require the trusted target-release Tool and catalog throughout agent-supported
  conflict resolution rather than restoring the unchanged old Tool pin.
- Bootstrap hosted updates with a verified released Tool before schema migration;
  document the one-time transition for older hosted workflows.
- Reject linked update roots, preserve EditorConfig glob case and bind update
  transactions to the authenticated manifest snapshot.
- Record customization consumer-procedure evidence and use runner-matchable
  diagnostic test cases so the required evidence gate remains complete.
- Build the framework's Governance Tool from its checkout instead of pinning
  a packaged local tool; preserve packaged-tool pins for consumers.
- Report source-declared test counts per feature and requirement as Markdown.
- Consolidate policy workflow setup and report source-only traceability and
  Markdown declaration diffs from the Tool in CI; prepare Tool 0.19.0 and
  Templates bundle 0.29.0 together.
- Fail source-report workflow steps when generation or diff commands fail.
- Reject unsupported local Tool versions before running the consumer policy
  workflow, while continuing to build the Tool from source in this repository.
- Cancel superseded repository Governance CI runs for the same pull request or
  ref, and document which GitHub Actions workflows are repository-owned versus
  distributed by the Governance template set.
- Use the source-built Governance Tool for repository-local validation instead
  of the packaged CLI pinned for consumers.
- Require schema-3 imports of runner-generated TRX with test details and
  governance metadata, propagate run issues into validation-matrix verdicts
  without counting them as test observations, and classify cleanup failures
  only after a same-ID result exists. Reject issue-only runs that cannot be
  attributed to a feature or requirement.
- Report repository validation by feature, target usage and declared
  validation-gap method, with explicit evidence-scope labels.
- Name changed relative paths when repository validation finds managed-file
  or ownership-manifest drift.
- Include all target-specific TRX runs in collected validation evidence.
- Run xUnit v3 metadata-filter verification on both supported target frameworks.
- Strip conditional-compilation wrappers from extracted source-only runner fixtures.
- Record completed TRX outcome verification as procedure evidence for FEAT-03-003.
- Include accepted validation-method names and configured validation-target
  IDs in ledger diagnostics.

## [0.18.0] - 2026-12-07

### Added

- Managed, path-scoped Copilot instructions for reviewing active and planned
  feature documents, specified by FEAT-09. Instructions cover policy and
  requirement conflicts, lifecycle format, implementation and test coverage,
  removals, truthful evidence and wording that requires continuous updates;
  they do not enable automatic review rules.
- Copilot pull-request review guidance for changelog entries and source-first
  synchronization of managed template assets.

### Changed

- Advance the Templates bundle to 0.20.0, preserving reviewed 0.17.0 ownership
  hashes and historical Tool identity for migration.
- Reorganize user documentation in plain English, separate it from contributor
  guidance, and add package-specific READMEs and an end-to-end example.
- Clarify profile selection, package availability versus hosted consumer
  verification, and the CLI reference and help text.
- Move each package's description and tags into its project file while
  preserving the evaluated package metadata.

## [0.17.0] - 2026-12-05

### Added

- Independently versioned `Mauve.Governance.Templates` package with build-generated
  template catalogs and reviewed historical bundle manifests.
- FEAT-08 specification for template packaging and typed repository operations.
- Per-package release verification, evidence and reproducibility checks for the
  thirteen-package set.

### Changed

- Replace the flat System.CommandLine interface with the declarative Mauve.Cli
  command tree.
- Replace string-dispatched repository setup with typed initialization, update
  and validation services.
- Record Tool and template bundle identities separately, preserving known
  0.2.0 through 0.16.0 migrations and same-bundle Tool updates.
- Move authored templates under the Templates project and refresh managed
  framework and example assets.

## [0.15.0] - 2026-12-03

### Added

- .NET 10 and .NET 11 support in one Governance Tool package.
- Project-aware source traceability parsing with explicit language and symbol
  overrides.
- Tool commands for release-note validation, package-manifest verification and
  SPDX/license release evidence.
- Tag-driven release workflow for GitHub Packages publishing and
  NuGet.org staging with build provenance.
- Improved doctor capability reports and consumer SDK provisioning in managed
  workflows.

[Unreleased]: https://github.com/mauve/Mauve.Governance/compare/v0.23.0...main
[0.23.0]: https://github.com/mauve/Mauve.Governance/releases/tag/v0.23.0
[0.22.0]: https://github.com/mauve/Mauve.Governance/releases/tag/v0.22.0
[0.21.0]: https://github.com/mauve/Mauve.Governance/releases/tag/v0.21.0
[0.20.0]: https://github.com/mauve/Mauve.Governance/releases/tag/v0.20.0
[0.19.0]: https://github.com/mauve/Mauve.Governance/releases/tag/v0.19.0
[0.18.0]: https://github.com/mauve/Mauve.Governance/releases/tag/v0.18.0
[0.17.0]: https://github.com/mauve/Mauve.Governance/releases/tag/v0.17.0
[0.15.0]: https://github.com/mauve/Mauve.Governance/releases/tag/v0.15.0
