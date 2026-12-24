# Mauve.Governance

Mauve.Governance helps teams describe repository rules, check selected rules
automatically, and keep evidence about what their tests actually ran.

Use it when you want to:

- install and update reviewed governance files without overwriting files your
  team owns;
- check the structure and metadata of feature documents;
- connect tests to the features and requirements they cover;
- keep source declarations separate from results observed in a test run; or
- report validation results for different platforms or environments.

## Choose a profile

Use `core` when you want the standard managed files and checks but do not want
to require a feature-document lifecycle. If your repository has feature
documents, this profile still checks their supported structure and metadata.

Use `core-requirements` when your team will maintain feature documents as part
of its normal work. This profile requires the active and planned
feature-document layout and checks those documents. See
[profiles and their checks](docs/profiles.md) for the full list and
limitations.

## What it checks

Both profiles provide the same baseline checks for managed-file integrity and
selected feature-document and test-metadata declarations. Neither profile
enforces every rule described in the governance policy, builds every consumer
project, or proves that a hosted workflow ran successfully.

The tool also provides separate commands and packages for source-only
traceability, metadata-bearing TRX test results, and validation matrices.
These reports answer different questions: source traceability describes
declared test links; TRX records outcomes reported by a test runner; a matrix
brings configured evidence together. None is a protected attestation.

## Get started

Start at the [user documentation index](docs/README.md). It links to:

- [enrolling a repository](docs/bootstrap.md);
- [profiles and their checks](docs/profiles.md);
- [testing and validation workflow](docs/testing-and-validation.md);
- [test metadata and TRX results](docs/testing-adapters.md);
- [source-only traceability](docs/traceability.md);
- [the command-line reference](docs/cli.md); and
- [package and release availability](docs/release.md).

The Tool and Templates bundle have separate versions. Check the release guide
before installing so you use a compatible, available version pair.

The installed Copilot skills also guide PR feedback iteration, change-impact
review, validation gaps, gate diagnosis and release-evidence review. PR
monitoring requires an active agent session; interrupted sessions need a
resumable handoff. Skill guidance is not an enforced gate or proof of a run.

## Policies and contributor information

The [Governance policy](docs/governance.md) is the authoritative policy for
this framework. A documented policy rule is not automatically enforced;
check the profile documentation for the checks that actually run.

Framework development instructions, architecture, test commands, package
development, and release procedures are in
[contributor documentation](docs/contributing/README.md). The documents under
`docs/Requirements/` describe feature contracts; they are not a user guide.
