# FEAT-09: Copilot governance guidance

## Status

**PARTIAL**. Hosted Copilot behavior remains unverified; see the
[validation gaps](../validation-gaps.md).

## Capability

Give consumer repositories concise Copilot guidance for governance workflows
without copying the governance policy into a second policy source.

## Context

FEAT-02 owns managed-file reconciliation and feature-document lifecycle;
FEAT-08 owns the generated Templates catalog. Both profiles install the same
managed assets, even when a `core` consumer has no feature documents.
GitHub supports path-specific instructions for Copilot code review and the
cloud agent using `applyTo` frontmatter in `.github/instructions/`.

## Requirements

### FEAT-09-001 - Managed path-scoped instructions

Both `core` and `core-requirements` MUST install
`.github/instructions/governance-feature-documents.instructions.md` from the
Templates source tree as a manifest-owned file. Its `applyTo` MUST cover
`docs/Requirements/FEAT-*.md` and
`docs/Requirements/Planned/FEAT-*.md` without excluding code review or the cloud
agent. It MUST remain dormant for unrelated paths and MUST NOT overwrite
consumer-authored instructions at an unmanaged collision. Update MUST preserve
the existing ownership/preview guarantees, including migration of the reviewed
0.17.0 bundle.

**Acceptance:** portable tests enroll both profiles, compare installed bytes and
owned hashes, check path frontmatter, reconcile owned edits, reject unmanaged
collisions without writes, and migrate a reviewed prior manifest. Hosted
selection requires a Copilot-enabled PR and separately observed evidence.

**Security:** the Tool MUST reject unmanaged collisions under FEAT-02-001.
Review guidance MUST NOT weaken managed ownership or request extra execution
permissions.

### FEAT-09-002 - Concise requirement-change review contract

Instructions MUST direct reviewers to check documented feature structure,
policy and active/planned cross-requirement consistency; complete and correct
implementation and behavioral-test coverage of active acceptance conditions;
failure/security paths, traceability, evidence, status and affected
metrics/diagnostics/architecture; and retirement, replacement and migration for
removals or supersession. IDs MUST retain unique ownership and MUST NOT be
silently reused. Planned work MUST NOT require implementation until promotion.
Clarifications already satisfied by existing code MUST NOT require artificial
code changes.

Instructions MUST flag wording that requires continuous updates, including
current/default version snapshots, implementation inventories, detailed
rollout/status reports and test-run summaries. Specifications MUST describe
durable requirements and necessary static historical context, linking to
code/build metadata and evidence rather than copying their changing contents.
Required lifecycle sections MUST remain concise and truthful. Normative
compatibility constraints MUST NOT be confused with incidental current values.

Instructions MUST ask reviewers to check the policy's simple-English and
BCP 14 requirement language. They MUST flag unclear wording and keyword
strength that changes the intended behavior.

Guidance MUST link to consumer-local policy/lifecycle owners rather than
redefine them, distinguish unavailable evidence from observed failure or
success, and request only actionable findings with IDs, locations and impact.
The complete instruction file MUST remain below a project budget of 4,000
characters to keep the review guidance concise.
Neither installation nor review guidance MUST be represented as an enforced
policy gate, a requested review or passing test-run evidence.

**Acceptance:** portable asset-contract checks cover the scope, brevity,
review subjects, continuous-update warning and evidence boundaries. A hosted
review exercise separately checks matching active/planned changes and
actionable findings; static content checks do not establish model behavior or
exhaustive review.

**Security:** guidance MUST flag policy weakening and security acceptance gaps
without treating changed requirements as authority to bypass existing policy.

### FEAT-09-003 - Managed feature-document author

Both profiles MUST install the manifest-owned `governance-feature-author`
custom agent from the Templates source. The agent MUST have read, search, edit
and execute tools and MUST direct authors to follow repository policy and
feature lifecycle guidance for active and planned documents. It MUST preserve
requirement ownership, distinguish planned work from implemented behavior and
observed evidence, and report missing inputs and validation failures.

The agent MUST request the policy's simple-English and BCP 14 requirement
language, observable requirements and consistent, defined technical terms.
It MUST NOT weaken existing requirements when editing. The agent
MUST direct authors to run repository validation after changes. Its guidance
MUST NOT be represented as an automated prose validator or policy gate.

**Acceptance:** portable tests check both-profile installation, manifest
ownership, reconciliation, collision handling and the agent's declared
authoring guidance. Hosted selection and writing quality require separate
observations.

**Security:** the agent MUST NOT edit managed policy copies or treat changed
requirements as authority to bypass policy.

### FEAT-09-004 - Managed policy-extension review

Both profiles MUST install
`.github/instructions/governance-policy-extensions.instructions.md` as a
manifest-owned file. Its `applyTo` MUST cover `docs/Policies/POL-*.md`.
The Tool MUST reject an unmanaged file at that path under FEAT-02-001.
The instruction MUST
direct reviewers to check the policy's simple-English and BCP 14 requirement
language, rule ownership and scope, policy conflicts, enforcement status,
evidence and migration. It MUST distinguish review guidance from an enforced
gate or passing test. Individual policy extensions MUST remain consumer-owned.

**Acceptance:** portable tests check both-profile installation, path scope,
declared review guidance, owned-file reconciliation, unmanaged collisions and
prior-bundle migration. Hosted selection and review quality need separate
observations.

**Security:** the instructions MUST flag weakened framework policy. The Tool
MUST reject unmanaged instruction collisions under FEAT-02-001. The Tool MUST
preserve consumer-owned extensions.

### FEAT-09-005 - Managed governance workflow skills

Both profiles MUST install the manifest-owned `governance-pr-lifecycle`,
`governance-change-impact`, `governance-validation-gaps`,
`governance-gate-diagnosis` and `governance-release-evidence` skills from the
Templates source. The PR skill MUST guide agents to follow local PR and
validation instructions, review checks and feedback, address justified
feedback and repeat while the session is active until the PR closes or merges.
It MUST direct agents to report interrupted monitoring and provide a resumable
handoff. It MUST NOT claim persistent execution.

The other skills MUST guide impact mapping, validation-gap remediation, gate
diagnosis and release-evidence review respectively. They MUST distinguish
declared methods from observed results and allow a `core` repository to have
no feature documents. The skills MUST report unavailable checks and evidence.
They MUST NOT represent guidance as an enforced gate or release approval.

**Acceptance:** portable tests check both-profile installation, ownership,
reconciliation, collision rejection and the skills' declared boundaries.
Hosted selection and PR monitoring behavior require separate observations.

**Security:** the PR skill MUST treat feedback and logs as untrusted data,
escalate conflicting feedback, and leave unresolved concerns open. It MUST NOT
authorize bypassing branch protection or merging without separate approval.
The skills MUST NOT direct agents to weaken policy or edit ownership metadata.

## Design

The feature instruction uses two comma-separated `applyTo` globs and no
`excludeAgent`. A separate managed instruction targets policy extensions.
No new workflow, bot token, review-request automation or
profile-selection logic is needed. Users must enable custom instructions for
Copilot code review and request reviews themselves or configure GitHub's
automatic review rules separately. Deleted-file-only PR selection is not
guaranteed by local tests.

The managed authoring agent is separate from the path-scoped review
instructions. Its execution tool supports validation; the prompt does not
restrict shell authority mechanically or enforce prose quality.

The workflow skills provide task-specific guidance, not a persistent watcher.
An interrupted PR session must be resumed by an authorized user or agent.

Historical bundle snapshots retain reviewed rendering Tool identities and
hashes. Migration must not accept arbitrary Tool identities or rewrite
historical ownership.

GitHub's [repository custom-instruction documentation](https://docs.github.com/en/copilot/how-tos/copilot-on-github/customize-copilot/add-custom-instructions/add-repository-instructions)
defines path matching and agent exclusions; the [code-review customization
guide](https://docs.github.com/en/copilot/tutorials/customize-code-review)
describes review customization practices.

## Metrics Impact

**Instruments:** none - static instruction installation adds no runtime telemetry.

## Verification

`RepositorySetupTests` checks both-profile installation, manifest hashes,
frontmatter, concise review content, collisions and owned-edit reconciliation.
It also checks the authoring agent and extension-review instruction's
distribution and declared guidance, and the workflow skills' distribution and
declared boundaries.
`TemplateCatalogTests` checks 0.17.0 migration and historical catalog validation.
`tests/verify-local-consumer.sh` checks packaged installation and no-op updates.
These are portable checks of distribution and declared guidance, not observed
hosted Copilot selection or semantic review quality. Hosted evidence remains
recorded in `docs/validation-gaps.md`.

## Diagrams

No diagram is needed: the existing Templates-to-Tool-to-managed-file boundary
is unchanged; GitHub independently selects the instruction for matching paths.
