# Changelog

All notable changes to Mauve.Governance are documented here. The format is
based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and
versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

### Changed

- Replace the flat System.CommandLine interface with the declarative Mauve.Cli
  command tree; the current source bundle advances to 0.16.0.

## [0.15.0] - 2026-12-03

### Added

- .NET 10 and .NET 11 support in one Governance Tool package.
- Project-aware source traceability parsing with explicit language and symbol
  overrides.
- Tool commands for release-note validation, package-manifest verification and
  SPDX/license release evidence.
- Tag-driven release workflow for GitHub Packages publishing and
  NuGet.org staging with build provenance.
- Improved doctor capability reports and consumer SDK provisioning in managed
  workflows.

[Unreleased]: https://github.com/mauve/Mauve.Governance/commits/main
[0.15.0]: https://github.com/mauve/Mauve.Governance/releases/tag/v0.15.0
