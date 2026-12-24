# Validation gaps and requirement evidence

The generic editable starter for this ledger is
`src/Mauve.Governance.Templates/templates/docs/validation-gaps.md`. This file is not manifest-owned
and updates must not overwrite its evidence. Include
a row for **every active requirement** in `docs/Requirements/`, even when
all tests pass. See the
[original Mauve.Governance Policy](../src/Mauve.Governance.Templates/templates/docs/governance.md)
and the installed
[policy](../governance.md). These entries identify declared
methods, not proof that a protected or hosted check passed.

| Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
| --- | --- | --- | --- | --- | --- | --- |
| FEAT-01-001 | portable automated | `Mauve.Governance.TestResults.Tests` | Governance maintainers |  | .NET test runner | Link the release run report. |
| FEAT-01-001 | environment-gated automated | `tests/Mauve.Governance.TestResults.Tests/MtpEvidenceTests.cs` | Governance maintainers | `portable` | Linux x64, NativeAOT toolchain, `GOVERNANCE_TEST_NATIVE_AOT=1` | NativeAOT verification is skipped unless enabled; hosted release evidence remains separate. |
| FEAT-01-002 | portable automated | `Mauve.Governance.TestResults.Tests` | Governance maintainers |  | .NET test runner | Link the release run report. |
| FEAT-01-003 | portable automated | `tests/verify-trx-metadata.sh` | Governance maintainers |  | Four pinned runners | Link the release run report. |
| FEAT-02-001 | portable automated | `RepositorySetupTests`, `tests/verify-release-updater.sh` | Governance maintainers |  | .NET test runner | Hosted release/PR evidence unavailable. |
| FEAT-02-002 | portable automated | `Mauve.Governance.Requirements.Tests`, `RepositorySetupTests` | Governance maintainers |  | .NET test runner | Feature-template scaffolding and preservation are checked locally. |
| FEAT-02-004 | portable automated | `CustomizationTests`, `tests/verify-local-consumer.sh` | Governance maintainers |  | .NET SDKs, isolated local feed | Structural checks and portable lifecycle only; agent semantic quality, hosted artifacts and crash recovery are not proven. |
| FEAT-03-001 | portable automated | `TestMetadataAnalyzerTests` | Governance maintainers |  | .NET test runner | Packaged analyzer requires a consumer build; source-only validation is not run evidence. |
| FEAT-03-002 | portable automated | `Mauve.Governance.Traceability.Tests` | Governance maintainers |  | .NET test runner | Declaration gate implemented; local-only consumers run it locally. Protected run proof remains separate. |
| FEAT-03-003 | portable automated | `tests/verify-trx-metadata.sh`, `tests/verify-trx-outcomes.sh`, `TrxEvidenceTests` | Governance maintainers |  | Four pinned runners, .NET 10/11 SDKs | Hosted runner evidence unavailable. |
| FEAT-04-001 | portable automated | `StructuredLoggingAnalyzerTests` | Governance maintainers |  | .NET test runner | Consumer build/catalog gate not implemented. |
| FEAT-06-001 | portable automated | `CliProcessTests.Release_notes_requires_annotated_tag_and_writes_the_matching_section` | Governance maintainers |  | .NET 10/11 SDK | Hosted tagged run validated release notes; consumer adoption remains separate. |
| FEAT-06-002 | portable automated | `CliProcessTests.Verify_packages_checks_exact_set_contents_and_manifest_fields` | Governance maintainers |  | .NET 10/11 SDK | 0.15.0 published on GitHub Packages and NuGet.org; signatures and restored payloads verified locally, hosted consumer restore unverified. |
| FEAT-07-001 | portable automated | `CliProcessTests` | Governance maintainers |  | .NET 10/11 SDK, Mauve.Cli 1.1.0 package | Local package build and process tests; external restore awaits Mauve.Cli 1.1.0 publication. |
| FEAT-08-001 | portable automated | `TemplateCatalogTests` | Governance maintainers |  | .NET 10/11 SDK | Distinct Tool/bundle versions and recorded-tool hash validation; hosted publication remains separate. |
| FEAT-08-002 | portable automated | `TemplateCatalogTests` | Governance maintainers |  | .NET SDK and build generator | Generated resource/catalog agreement and malformed-input rejection; source declarations are not execution evidence. |
| FEAT-08-003 | portable automated | `TemplateCatalogTests`, `RepositorySetupTests` | Governance maintainers |  | .NET test runner | Typed operations preserve check/apply/validation and ownership safety. |
| FEAT-08-004 | portable automated | `tests/verify-local-consumer.sh` | Governance maintainers |  | Isolated local feed, .NET 10/11 SDK | Local package smoke only; hosted release publication is environment-gated. |
| FEAT-09-001 | portable automated | `RepositorySetupTests`, `TemplateCatalogTests`, `tests/verify-local-consumer.sh` | Governance maintainers |  | .NET 10/11 SDK, isolated local feed | Distribution and migration checks are separate from hosted Copilot selection. |
| FEAT-09-002 | portable automated | `RepositorySetupTests.Installed_feature_review_instructions_cover_lifecycle_and_truthful_evidence` | Governance maintainers |  | .NET test runner | Static guidance checks do not prove semantic review quality; hosted Copilot exercise has not run. |
| FEAT-09-003 | portable automated | `RepositorySetupTests`, `TemplateCatalogTests` | Governance maintainers |  | .NET test runner | Static agent checks do not prove hosted selection or writing quality. |
| FEAT-09-004 | portable automated | `RepositorySetupTests`, `TemplateCatalogTests` | Governance maintainers |  | .NET test runner | Static instruction checks do not prove hosted selection or review quality. |
| FEAT-09-005 | portable automated | `RepositorySetupTests` | Governance maintainers |  | .NET test runner | Static skill checks do not prove hosted selection or continuous PR monitoring. |
| FEAT-10-001 | portable automated | `ValidationTargetsTests`, `tests/verify-local-consumer.sh` | Governance maintainers |  | .NET SDK, local package feed | Hosted consumer enrollment remains unverified. |
| FEAT-10-002 | portable automated | `TrxEvidenceTests`, `tests/verify-trx-metadata.sh` | Governance maintainers |  | .NET test runner | Hosted target execution remains unverified. |
| FEAT-10-003 | portable automated | `ValidationGapsTests`, `ValidationMatrixTests` | Governance maintainers |  | .NET test runner | Method vocabulary and repository target diagnostics are covered; manual observations require independent provenance. |
| FEAT-10-004 | portable automated | `ValidationMatrixTests`, `CliProcessTests`, `tests/verify-matrix-case-completeness.sh` | Governance maintainers |  | .NET test runner | Some static case renderings remain unmatched; hosted evidence is unverified. |
| FEAT-11-001 | portable automated | `ChangelogReleaseNotesTests` | Governance maintainers |  | .NET 11 SDK | Direct validation covers current-version extraction and default same-minor behavior. |
| FEAT-11-002 | portable automated | `tests/verify-feat-11.sh` | Governance maintainers |  | .NET 11 SDK | Local package and task build are exercised; external consumer publication remains separate. |
| FEAT-11-003 | portable automated | `ChangelogReleaseNotesTests` | Governance maintainers |  | .NET 11 SDK | Consumer property/default behavior is covered locally; hosted consumer package install is separate evidence. |
| FEAT-11-004 | portable automated | `ChangelogReleaseNotesTests`, `VersionValueTests` | Governance maintainers |  | .NET 11 SDK | Missing or invalid changelog entries are rejected before packaging. |
| FEAT-11-005 | portable automated | `tests/verify-feat-11.sh` | Governance maintainers |  | .NET 11 SDK, isolated local package feed | Custom nuspec punctuation, explicit notes and existing NuspecProperties are covered locally; external publication remains separate evidence. |
| FEAT-01-003 | portable automated | `tests/verify-local-consumer.sh` | Governance maintainers |  | .NET 10 SDK, isolated local package feed | Synthetic packaged MSTest consumer; not protected evidence or a product acceptance run. |
| FEAT-02-001 | portable automated | `tests/verify-local-consumer.sh` | Governance maintainers |  | .NET 10 SDK, isolated local package feed | Both profiles, local Tool restore, update checks and editable-file preservation; no public publication. |
| FEAT-03-001 | portable automated | `tests/verify-local-consumer.sh` | Governance maintainers |  | .NET 10 SDK, isolated local package feed | Packaged analyzer build rejects missing metadata; consumer must enable its own build gate. |
| FEAT-04-001 | portable automated | `tests/verify-local-consumer.sh` | Governance maintainers |  | .NET 10 SDK, isolated local package feed | Packaged logging analyzer build is separate from diagnostic catalog verification. |
| FEAT-03-001 | waived |  | Governance maintainers | `portable` |  | approver: Governance maintainers; reason: Source diagnostic constants are unsupported in xUnit case identity matching; expiry: 2027-12-31 |
| FEAT-03-002 | waived |  | Governance maintainers | `portable` |  | approver: Governance maintainers; reason: Long multi-argument xUnit case identities cannot be matched reliably; expiry: 2027-12-31 |
| FEAT-04-001 | waived |  | Governance maintainers | `portable` |  | approver: Governance maintainers; reason: Long multi-argument xUnit case identities cannot be matched reliably; expiry: 2027-12-31 |
| FEAT-08-002 | waived |  | Governance maintainers | `portable` |  | approver: Governance maintainers; reason: Control characters are unsupported in xUnit case identity matching; expiry: 2027-12-31 |
| FEAT-Payments-01 | portable automated | `tests/verify-metadata-filters.sh` | Governance maintainers |  | Framework fixture runners | Link the release run report. |
| FEAT-Payments-02 | portable automated | `tests/verify-metadata-filters.sh` | Governance maintainers |  | Framework fixture runners | Link the release run report. |
| FEAT-Payments-03 | portable automated | `tests/verify-metadata-filters.sh` | Governance maintainers |  | Framework fixture runners | Link the release run report. |
| FEAT-Payments-04 | portable automated | `tests/verify-metadata-filters.sh` | Governance maintainers |  | Framework fixture runners | Link the release run report. |

Use one row per method when a requirement has multiple methods. Classify
each as **missing**, **manual**, **portable automated**, **environment-gated
automated**, or **waived**. Link the test or manual procedure, name gated
prerequisites, and record actual evidence separately from the intended
method. A waiver needs an approver, owner, reason and expiry; it never
counts as a pass. A missing or unavailable test is a gap, not an observed
success or skip. The source declaration gate validates this ledger; the
separate matrix merges it with manual and TRX run reports; its optional
`--verify` mode accepts a valid waiver without presenting it as a pass.
Alternatives to a C# source test need a
repository-local procedure file in the Evidence or procedure column.
Waivers record `approver: Name; reason: Explanation; expiry: YYYY-MM-DD`
in Gap or waiver details and an Owner in its own column. A missing-only
row fails the declaration gate.
