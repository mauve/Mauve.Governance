# FEAT-02 planned: reviewable governance updates

## Status

**PLANNED**. A consumer-side release watcher and automatic update-PR workflow
are bundled. The self-hosted CI fixture verifies local Git PR creation,
refresh and refusal to replace unmanaged branch edits, but no trusted release has been
published, no GitHub App enrollment has been verified and no hosted update
PR has been observed.

## Capability

After one-time enrollment, each repository can propose upgrades to its
managed governance files without rewriting the default branch or touching
consumer-owned paths.

## Context

FEAT-02-001 owns local reconciliation and unmanaged-file protection; FEAT-08
owns the independently versioned template bundle. This proposal covers the
hosted release-discovery and GitHub App boundary around those operations.
Local fixtures do not establish that release publication, App enrollment or
hosted PR creation succeeds in a consumer repository.

## Requirements

### FEAT-02-003 - Safe automatic update proposals

A pinned consumer-side scheduled/manual workflow MUST check a trusted,
integrity-verified governance release, reconcile only manifest-owned paths,
run the applicable source checks and open or refresh one reviewable PR. It
MUST NOT execute untrusted PR code with a write token. An unenrolled
repository cannot self-update; it requires explicit one-time bootstrap.
The reviewed workflow bootstrap MUST perform release discovery, package digest
verification and exact released-Tool installation outside the checkout.
The new Tool MUST own local reconciliation, manifest reading and staging before
the workflow acquires its PR-write token. An older installed Tool MUST NOT
resume after a schema migration. The workflow, not a
repository-copied shell updater, MUST perform GitHub App authorization
and PR creation or refresh.

**Acceptance:** fixtures verify digest rejection, exact Tool installation,
owned-path staging, repeatable PR refresh and refusal to replace unmanaged
branch changes. A future enrolled consumer exercise must additionally verify
the trusted published release, GitHub App permission boundary, source
validation and reviewable hosted PR without direct default-branch writes.

**Security:** a newer release or malicious PR cannot silently acquire
ownership of unrelated files or modify protected branches. The bundled
workflow restricts its write token to PR creation after validation; hosted
verification of that boundary remains outstanding.

## Metrics Impact

**Instruments:** none - the update workflow proposal adds no runtime instruments.

## Verification

`ReleaseUpdaterTests`, the [release-updater fixture](../../../tests/verify-release-updater.sh)
and the [update-PR fixture](../../../tests/verify-update-pr.sh) cover local
integrity checks, ownership and Git branch reconciliation. Hosted release
discovery, GitHub App enrollment and actual consumer PR creation remain
unobserved. These portable fixtures are not hosted acceptance evidence.

## Diagrams

```mermaid
flowchart LR
    Release["Trusted release and package digests"] --> Tool["Verified released Tool bootstrap"]
    Tool --> Validate["Reconcile owned paths and validate"]
    Validate --> App["Acquire scoped GitHub App PR token"]
    App --> PR["Create or refresh reviewable PR"]
    PR --> Review["Human review before default-branch changes"]
```
