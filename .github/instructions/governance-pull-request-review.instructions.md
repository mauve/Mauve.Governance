---
applyTo: "**"
---

# Review pull requests

Apply these repository-specific checks to every pull request.

## Changelog

The root [changelog](../../CHANGELOG.md) and
[release procedure](../../docs/contributing/release-process.md) own these
repository-specific checks.

- For ordinary pull requests, require an entry in the root `CHANGELOG.md`
  under `## [Unreleased]`. The entry should describe the change clearly and
  accurately, including maintenance or documentation changes when they are
  the purpose of the pull request.
- Do not require a release version or date for unreleased work. Do not change
  existing release entries unless the pull request prepares a release.
- For release preparation, check that the appropriate `Unreleased` entries
  move into one dated release section and that remaining unreleased work stays
  under `Unreleased`. Do not require the moved entries to remain duplicated.
- Report a missing or inaccurate entry as an actionable review finding.

## Package versions

- Flag bumps to this repository's package versions, including the Tool/package
  set and Templates version, unless the pull request prepares a release.
  Ordinary changes stay in `Unreleased` without a package version bump.
- For release preparation, check package versions and related metadata against
  the dated changelog section and the
  [release procedure](../../docs/contributing/release-process.md). This rule
  does not prevent updates to third-party dependency versions.

## Template source and installed copies

Follow the canonical policy's
[managed assets rule](../../src/Mauve.Governance.Templates/templates/docs/governance.md#mg-pol-005---managed-assets-and-updates).

When a pull request adds, changes, or removes a consumer-distributed
Governance asset:

- Treat `src/Mauve.Governance.Templates/templates/` as the authored source.
  Update it first; do not make an installed copy the only source of a change.
- Identify each asset's ownership behavior. For manifest-owned files, update
  every in-repository consumer copy through the normal Governance update path,
  including examples where applicable. Do not hand-edit generated copies.
- Verify that managed copies match the authored templates and that their
  ownership-manifest hashes and bundle metadata are current. If the bundle
  version changes, check its history snapshot and dependent package metadata.
- For editable starter files, preserve consumer-owned changes; do not require
  an expanded starter to match its template byte-for-byte.
- Flag source-only changes with stale installed copies, and installed-copy
  changes that have no corresponding source change or documented reason.
- When feature or `docs/Policies/POL-*.md` extension requirements change,
  review simple-English wording and BCP 14 keyword strength against the
  canonical policy's
  [requirement language](../../src/Mauve.Governance.Templates/templates/docs/governance.md#requirement-language).
  Check that the distributed path-scoped feature and
  extension review instructions cover their respective document paths.

These instructions guide review; they are not an automated gate or proof that
a review or validation ran.
