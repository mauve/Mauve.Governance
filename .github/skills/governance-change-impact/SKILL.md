---
name: governance-change-impact
description: Map a proposed change to requirements, tests and validation impact.
---

> **Managed file: do not edit directly.** This skill is copied from
> Mauve.Governance. Keep repository-specific guidance outside managed paths.

Read `AGENTS.md`, applicable local instructions and `governance.md`. Inspect
the requested change, relevant implementation and repository context. Where
present, map affected active and planned requirements to behavioral tests,
`docs/validation-targets.md`, `docs/validation-gaps.md`, diagnostics,
metrics, architecture and compatibility or migration concerns. Identify
affected IDs, paths, gaps and uncertain links with evidence.

Do not invent requirements or treat planned features, source declarations,
skips or unavailable environments as passing test runs. A `core` repository
may have no feature documents; report their absence without inventing a
lifecycle obligation. Use the existing feature-author agent for requested
feature-document edits, and make changes only when authorized.
