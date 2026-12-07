# Releases and package availability

The Governance Tool and Templates bundle have separate version numbers.
Enrollment needs both: install a Tool version and pass its compatible bundle
version to `governance repo init`.

These guides use the command tree introduced in Tool `0.17.0`; older releases
do not support these commands. Check the
[GitHub releases](https://github.com/mauve/Mauve.Governance/releases) and your
trusted package feed for a compatible Tool and bundle. If unavailable, use the
[local consumer procedure](contributing/local-consumer.md).

A source-tree version or successful CI build does not prove publication.
Do not mix a Tool release with a bundle from a different release unless the
release notes say that pair is supported.

## Package feeds

The Tool and libraries are distributed as NuGet packages. The release page
links to release notes and available artifacts. GitHub Packages may require
authentication even when a package is public. Use the package source
configured by your organization.

The `Mauve.Governance.Templates` package is a Tool dependency. Consumer
repositories should install the Tool, not reference Templates directly.

For package-specific purpose and setup, see the README included in each
NuGet package. For source-build, local-feed, and publication procedures, see
[contributor release procedures](contributing/release-process.md).
