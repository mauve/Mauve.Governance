---
name: governance-validation-gaps
description: Review and remediate requirement validation targets and gap declarations.
---

> **Managed file: do not edit directly.** This skill is copied from
> Mauve.Governance. Keep repository-specific guidance outside managed paths.

Read `AGENTS.md`, local instructions and `governance.md`. For the selected
active requirement, inspect its acceptance conditions, actual tests,
`docs/validation-targets.md` and `docs/validation-gaps.md`. Determine each
applicable target and declared method; omission of a feature target means all
configured targets. Identify missing or mismatched coverage, prerequisites
and evidence. A `core` repository may have no feature documents; report that
condition rather than inventing requirements.

When authorized, correct consumer-owned declarations and add behavioral tests
or repository-local procedures. Record manual methods or waivers only with
their required inputs and approvals; never invent observations or approvals.
Run applicable repository validation and affected tests. Distinguish source
declarations, waivers, skipped runs and unavailable environments from observed
passing results. Use the existing test-evidence skill for TRX import.
