---
name: governance-release-evidence
description: Review observed release evidence and disclose missing validation.
---

> **Managed file: do not edit directly.** This skill is copied from
> Mauve.Governance. Keep repository-specific guidance outside managed paths.

Read `AGENTS.md`, local release instructions and `governance.md`. Identify the
release and artifact being assessed. Inspect actual target-scoped test reports,
the validation-gap ledger and matrix when present, required CI gates and
available supply-chain records. Check provenance and applicable targets; use
the existing test-evidence skill to import selected TRX files when needed.
A `core` repository may not have feature documents; report missing inputs
without inventing them.

Report observed passing, failing, stale, unavailable, skipped, waived and
non-applicable inputs separately. Source declarations and planned checks are
not executed evidence; a waiver is not a pass. A report-only matrix is not a
protected gate or signed attestation. Do not approve, publish or represent a
release as verified without the required observed evidence and authorization.
