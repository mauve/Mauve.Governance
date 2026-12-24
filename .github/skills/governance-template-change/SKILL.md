---
name: governance-template-change
description: Change consumer-distributed Governance templates and reconcile managed copies.
---

Read `AGENTS.md`, `docs/AGENT_INSTRUCTIONS.md`, `docs/governance.md` and
`docs/contributing/release-process.md`. Build and run Governance from this
checkout. Before editing templates, validate the framework and example
enrollments and follow the release procedure for the current-version history
snapshot from their trusted manifests. Never change published snapshots.

Edit the authored asset under `src/Mauve.Governance.Templates/templates/`.
Register its ownership in the catalog when needed. Use the checkout-built
Tool's normal update path for the framework and example; never hand-edit
managed copies, hashes or customization bases. Preserve consumer-owned
scaffolds and resolve unmanaged collisions explicitly. Do not bump package
versions for ordinary changes.

Update the owning requirements, tests, documentation and Unreleased changelog
as applicable. Run repository validation and focused installation, ownership,
update and collision tests. Distinguish local asset-contract checks from
observed hosted Copilot behavior and report unavailable evidence.
