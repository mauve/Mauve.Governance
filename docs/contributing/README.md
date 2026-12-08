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

Contributor instructions describe project workflow. They do not prove that a
test, hosted workflow, or protected environment actually ran.
