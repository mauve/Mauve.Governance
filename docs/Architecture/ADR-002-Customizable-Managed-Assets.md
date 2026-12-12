# ADR-002: Inline customization with authenticated upstream bases

## Status

Accepted.

## Context

[FEAT-02-004](../Requirements/FEAT-02-Managed-Repository-Assets.md) needs consumer
edits to survive upstream updates without transferring policy ownership.
[FEAT-08-002](../Requirements/FEAT-08-Template-Package-And-Repository-Operations.md)
owns explicit catalog capabilities. Historical hashes alone cannot reconstruct
the original text for a three-way merge.

## Decision

Explicitly classify each template. `style-guide.md` is inline-customizable.
Store its upstream text under `.mauve-governance/customizations/` and
authenticate it using catalog-reviewed manifest hashes. No consumer-result
hash or record command is needed. Current target text is the local merge
input. New upstream text becomes the next base only after a successful update.

Scaffold `.editorconfig` once as consumer-owned input for formatting and IDE
quick-fixes. Manage `.globalconfig` exactly and place the required analyzer
severity baseline there. A matching `.editorconfig` setting takes precedence,
so configuration validation must reject attempts to weaken required
Governance severities.

Use bounded deterministic line-based merging. Overlapping changes and merge
complexity limits become conflicts, not guessed resolutions. Build the whole
plan before writing. Export conflicts only to a new external directory.
A resolution has a sibling `inputs.sha256` binding the path and three input
texts; it is a stale-input guard, not a signature or human approval.
Revalidate input state before application. Roll back handled I/O failures and
report rollback failures explicitly. This is not a crash-safe filesystem transaction.

Keep canonical policy and executable assets exact-managed. Structural invariant
checks protect known boundaries; prose semantics still need review.

## Alternatives

Companion-only extensions cannot express all root-file changes. Managed regions
are fragile when markers, key ordering and scope change. Detaching forfeits
upstream reconciliation. Explicit registration and record commands add ceremony
without authenticating consumer intent.

## Consequences

Consumers can edit eligible files immediately. Update PRs include new upstream
bases and merged targets. Authentic bases are mandatory: migration of a modified
legacy file fails when only its old hash is available. Conflict artifacts may
contain private text and need appropriate retention and access controls.
