# Releases and package availability

The Governance Tool and Templates bundle have separate version numbers.
Enrollment needs both: install a Tool version and pass its compatible bundle
version to `governance repo init`.

Before installing, check the
[GitHub releases](https://github.com/mauve/Mauve.Governance/releases) and the
package feeds available to your organization. A version in the source tree
or a successful CI build does not mean that version has been published or is
available from your feed. Do not mix a Tool release with a bundle from a
different release unless the release notes say that pair is supported.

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
