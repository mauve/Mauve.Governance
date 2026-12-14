# Mauve.Governance documentation

This page helps you find the right guide. User guides explain how to use
Mauve.Governance. Repository-development instructions are collected under
[Contributing](contributing/README.md).

## Start here

- [Enroll or update a repository](bootstrap.md)
- [Choose a profile and understand its checks](profiles.md)
- [Check package and release availability](release.md)

## Test evidence

- [Follow the testing and validation workflow](testing-and-validation.md)
- [Add test metadata and collect TRX results](testing-adapters.md)
- [Generate source-only test traceability](traceability.md)
- [Configure validation targets and build an evidence matrix](validation-targets.md)

## Policy and reference

- [Governance policy](governance.md) — normative requirements and their
  enforcement boundaries
- [Command-line reference](cli.md)

## Package reference

Each package page is included with its NuGet package:

- [Governance Tool](../src/Mauve.Governance.Tool/README.md)
- [Requirements validation](../src/Mauve.Governance.Requirements/README.md)
- [Test-run evidence](../src/Mauve.Governance.TestResults/README.md)
- [Test metadata and framework adapters](../src/Mauve.Governance.Testing/README.md)
- [Source traceability](../src/Mauve.Governance.Traceability/README.md)
- [TRX logger](../src/Mauve.Governance.Testing.TrxLogger/README.md)
- [Analyzer packages](../src/Mauve.Governance.Testing.Analyzers/README.md)

Framework adapters and analyzer packages have their own focused README files
beside their project files.

## Repository maintenance

The [validation-gap ledger](validation-gaps.md) records this repository's
declared validation methods and gaps. It is not a consumer getting-started
guide. Framework architecture, feature specifications, and repository
contribution procedures are linked from
[Contributing](contributing/README.md).
