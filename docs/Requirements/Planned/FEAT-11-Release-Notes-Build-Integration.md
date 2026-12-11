# FEAT-11 planned: release-notes build integration

## Status

**PLANNED**. A reusable MSBuild task package for changelog-to-package release-note extraction is not implemented yet.

## Capability

Allow a NuGet package or build extension to derive the current package's `PackageReleaseNotes` from the repository's `CHANGELOG.md` without requiring each consumer repository to duplicate custom MSBuild logic.

## Context

NuGet package metadata is version-scoped and should describe the exact version being packed rather than the complete history of a project. A repository may keep a human-readable changelog file as the canonical source of truth, but the package metadata must be set from the current version block before `Pack` completes.

The same requirement applies to consumer repositories that want a simple setup: they should be able to install a build package and inherit extraction logic automatically, rather than copying `<UsingTask>`, `<Target>`, and task assembly plumbing into every project.

## Requirements

### FEAT-11-001 - Current-version changelog extraction

The build integration SHOULD locate the latest version section in `CHANGELOG.md` for the current package version and use that text as the package's `PackageReleaseNotes` metadata during packing.

**Acceptance:** a future implementation sets `PackageReleaseNotes` to only the current version's notes and leaves earlier changelog entries out of package metadata.

**Security:** the extraction logic MUST NOT evaluate project or environment data beyond the changelog file and current package version, and MUST NOT silently fall back to stale metadata when the target version is missing.

### FEAT-11-002 - Reusable MSBuild task package

The extraction logic SHOULD be packaged as a reusable MSBuild build asset that installs cleanly into consumer repositories with a small package reference or import.

**Acceptance:** a future implementation packages the custom task assembly and related targets in a NuGet package such that consumer repositories only need a simple package reference or equivalent import to enable automatic release-note generation.

**Security:** the build package MUST NOT execute arbitrary repository code during install or restore, and it MUST declare its build-time behavior and file paths explicitly so that consumers understand what is being injected into their build.

### FEAT-11-003 - Consumer ergonomics

Consumer repositories SHOULD be able to opt into the behavior with a single package reference or equivalent supported bootstrap step, without repeating custom MSBuild task definitions in each project file.

**Acceptance:** a future documentation or sample repository demonstrates the minimal consumer setup and confirms that the generated metadata is populated during `dotnet pack`.

**Security:** opt-out or override mechanisms MUST remain explicit; disabled or missing package metadata MUST never be interpreted as passing evidence for a package release.

### FEAT-11-004 - Failure handling and diagnostics

The build integration MUST fail clearly when the changelog file is missing, the current version section is absent, or the extracted notes are empty.

**Acceptance:** a future implementation emits a build diagnostic that identifies the missing or unmatched version and prevents a package from shipping with incomplete metadata.

**Security:** an unresolved release-notes section MUST NOT silently produce a blank or stale `PackageReleaseNotes` value.

## Metrics Impact

**Instruments:** none - this feature changes build-time packaging metadata, not runtime telemetry.

## Verification

No implementation or passing test exists. Future tests should verify:

- extraction of the current version block from `CHANGELOG.md`
- exclusion of earlier versions and `Unreleased` content from package metadata
- failure when the version section is missing
- one-line consumer setup through a packaged MSBuild asset
- opt-out or override behavior where supported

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
