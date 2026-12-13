# Contributing to Mauve.Governance

This section is for people changing the Mauve.Governance framework. For
consumer setup and use, start with the [user documentation](../README.md).

## Repository rules

- Read [AGENTS.md](../../AGENTS.md) and
  [repository-specific agent instructions](../AGENT_INSTRUCTIONS.md).
- Follow the repository [style guide](../../style-guide.md).
- Follow the canonical [Governance policy](../governance.md).
- Treat `docs/Requirements/` as the owner of feature contracts and follow its
  [feature lifecycle](../Requirements/README.md).
- Treat files listed in `.mauve-governance/manifest.json` as managed. Change
  their authored sources under `src/Mauve.Governance.Templates/templates/`;
  do not edit installed copies directly.
- For commands run against this repository, use the source-built Tool via
  `dotnet run --project src/Mauve.Governance.Tool -f net11.0 -- ...`.
  Packaged-tool invocations belong in isolated consumer tests and consumer
  workflows.

## GitHub Actions workflow ownership

The workflows have two owners. The distinction matters when changing them.

### Mauve.Governance repository-owned

- `.github/workflows/governance.yml` builds, tests and validates this
  framework repository.
- `.github/workflows/release.yml` verifies and stages framework packages,
  then drafts releases.

### Governance template-set-owned

- `.github/workflows/governance-policy.yml` validates consumer policy.
  Its source is
  `src/Mauve.Governance.Templates/templates/.github/workflows/governance-policy.yml`.
- `.github/workflows/governance-update.yml` proposes consumer managed-asset
  updates. Its source is
  `src/Mauve.Governance.Templates/templates/.github/workflows/governance-update.yml`.

The template-set workflows are also installed at the repository root and in
the MSTest example, where their paths are listed in ownership manifests.
Those copies are not repository-owned variants: make changes in the template
source, then propagate them through the normal bundle update process. The
repository-owned CI and release workflows are not distributed by the
Templates package.

## Framework design

- [Architecture and trust boundaries](../ARCHITECTURE.md)
- [Historical extraction decisions](../EXTRACTION.md)
- [Declarative command-tree decision](../Architecture/ADR-001-Declarative-Command-Tree.md)
- [Feature requirements](../Requirements/README.md)
- [Validation-gap ledger](../validation-gaps.md)
- [Validation-target catalog](../validation-targets.md)

## Development and release

Run Governance from this checkout with
`dotnet run --project src/Mauve.Governance.Tool -f net11.0 -- <arguments>`.
Do not install or pin a packaged Governance Tool in this repository.
Its ownership manifest records `ToolSource: checkout`; updates preserve the
absence of `.config/dotnet-tools.json`. Consumer repositories still pin the
packaged Tool by default.
To migrate an existing framework enrollment, run the source Tool with
`repo update . --apply --use-source-tool`. Use `--check` instead of `--apply`
to preview the removal; a modified or unmanaged tool manifest blocks it.

- [Local package consumer procedure](local-consumer.md)
- [Package and release procedures](release-process.md)
- Test projects and verification scripts are under `tests/`.
- The solution contains an intentional failure fixture; use the focused
  commands in the repository Governance workflow rather than running an
  unfiltered solution-wide test command.

Run the MTP evidence integration tests with
`dotnet test tests/Mauve.Governance.TestResults.Tests --filter FullyQualifiedName~MtpEvidenceTests`.
The managed test runs by default. To also publish and run the NativeAOT fixture,
set `GOVERNANCE_TEST_NATIVE_AOT=1` on Linux x64 with the NativeAOT toolchain
installed. Otherwise that test is reported as skipped.

Contributor instructions describe project workflow. They do not prove that a
test, hosted workflow, or protected environment actually ran.
