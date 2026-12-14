# FEAT-11: release-notes build integration

## Status

**IMPLEMENTED**. A reusable MSBuild build asset extracts the current package release notes from `CHANGELOG.md` and sets `PackageReleaseNotes` during pack. The feature currently targets the repo's supported SDK setup and adds direct validation for the default same-minor window, configured release windows, and missing-version failure paths.

## Capability

Allow a NuGet package or build extension to derive the current package's `PackageReleaseNotes` from the repository's `CHANGELOG.md` without requiring each consumer repository to duplicate custom MSBuild logic.

## Context

NuGet package metadata is version-scoped and should describe the exact version being packed rather than the complete history of a project. A repository may keep a human-readable changelog file as the canonical source of truth, but the package metadata must be set from the current version block before `Pack` completes.

The same requirement applies to consumer repositories that want a simple setup: they should be able to install a build package and inherit extraction logic automatically, rather than copying `<UsingTask>`, `<Target>`, and task assembly plumbing into every project.

## Requirements

### FEAT-11-001 - Current-version changelog extraction

The build integration SHOULD locate the latest version section in `CHANGELOG.md` for the current package version and use that text as the package's `PackageReleaseNotes` metadata during packing.

**Acceptance:** the implementation sets `PackageReleaseNotes` to only the relevant changelog entries for the current version and excludes earlier versions and `Unreleased` content when the package version is within a release section.

**Security:** the extraction logic MUST NOT evaluate project or environment data beyond the changelog file and current package version, and MUST NOT silently fall back to stale metadata when the target version is missing.

### FEAT-11-002 - Reusable MSBuild task package

The extraction logic SHOULD be packaged as a reusable MSBuild build asset that installs cleanly into consumer repositories with a small package reference or import.

**Acceptance:** the project packages custom task assembly and targets so consumer repositories can enable automatic release-note generation with a build asset import and explicit properties.
Multi-targeted projects must also receive the build assets in the outer packing
build, so `GenerateNuspec` sees the changelog-derived metadata.
The task assembly is a build asset rather than a framework-specific library
asset, so consumer target frameworks do not block package restore.

**Security:** the build package MUST NOT execute arbitrary repository code during install or restore, and it MUST declare its build-time behavior and file paths explicitly so that consumers understand what is being injected into their build.

### FEAT-11-003 - Consumer ergonomics

Consumer repositories SHOULD be able to opt into the behavior with a single package reference or equivalent supported bootstrap step, without repeating custom MSBuild task definitions in each project file.

**Acceptance:** the asset exposes `MauveGovernanceReleaseNotesEnabled`, `MauveGovernanceChangelogPath`, and `MauveGovernanceReleaseNotesCount` to control enablement, changelog path, and window size for the package metadata.

**Security:** opt-out or override mechanisms MUST remain explicit; disabled or missing package metadata MUST never be interpreted as passing evidence for a package release.

### FEAT-11-004 - Failure handling and diagnostics

The build integration MUST fail clearly when the changelog file is missing, the current version section is absent, or the extracted notes are empty.

**Acceptance:** the task throws a clear `InvalidOperationException` or build failure if the target version is missing or the requested window is invalid, preventing a package from shipping with incomplete metadata.

**Security:** an unresolved release-notes section MUST NOT silently produce a blank or stale `PackageReleaseNotes` value.

### FEAT-11-005 - Custom nuspec release-note substitution

The build integration SHOULD expose a supported escaped substitution property for custom nuspec files when `NuspecFile` is set.

**Acceptance:** the custom nuspec can reference `MauveGovernanceNuspecReleaseNotes` in `NuspecProperties` inside a CDATA `releaseNotes` element and preserve multiline text, XML punctuation, and MSBuild property punctuation in the package metadata. Existing `NuspecProperties` entries MUST remain intact, and explicit `PackageReleaseNotes` values MUST take precedence over changelog extraction.

**Security:** custom nuspec escaping MUST NOT alter `PackageReleaseNotes` for normal SDK-generated nuspecs. The build integration MUST NOT add generated nuspec properties when release-note generation is disabled.

## Metrics Impact

**Instruments:** none - this feature changes build-time packaging metadata, not runtime telemetry.

## Verification

The implementation is exercised by `tests/Mauve.Governance.TestResults.Tests/ChangelogReleaseNotesTests.cs`, which covers:

- default same-minor window extraction
- explicit release-window configuration
- zero-window validation failure
- missing-version validation failure
- missing changelog file failure
- empty current-version section failure
- duplicate-version heading rejection
- build-metadata acceptance and prerelease ordering

`tests/Mauve.Governance.TestResults.Tests/VersionValueTests.cs` covers version
parsing, ordering, equality and malformed input directly.

The direct focused verification command was:

`dotnet test tests/Mauve.Governance.TestResults.Tests/Mauve.Governance.TestResults.Tests.csproj --nologo --filter 'FullyQualifiedName~ChangelogReleaseNotesTests|FullyQualifiedName~VersionValueTests'`

`tests/verify-feat-11.sh` packs an isolated consumer, verifies configuration
overrides and custom nuspec punctuation, verifies existing nuspec properties,
and checks that missing and empty changelogs fail the pack.

## Diagrams

```mermaid
flowchart LR
    Repo[Repository source] --> Changelog[CHANGELOG.md]
    Version[Package version] --> Task[Release-notes task]
    Changelog --> Task
    Task --> Notes[PackageReleaseNotes]
    Notes --> Pack[dotnet pack]
    Pack --> NuGet[NuGet package metadata]

    BuildPkg[Build asset package] --> Consumer[Consumer repo]
    Consumer --> OneLine[Single package reference / import]
    OneLine --> Task
```
