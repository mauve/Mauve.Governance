# Mauve.Governance.Logging.Analyzers

This analyzer checks supported `Microsoft.Extensions.Logging` calls for
constant structured message templates (`MGLOG002`) and nonzero constant
numeric event IDs (`MGLOG001`).

Add the package to the projects whose logging calls you want checked, then
require those projects to build in CI. The analyzer does not validate your
diagnostic catalog. Error and Critical event IDs need troubleshooting
entries under the repository's own policy.

The managed `.globalconfig` alone does not install the package or run a
consumer build. See the
[profile guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/profiles.md)
for the current enforcement boundary. This analyzer targets
`netstandard2.0`.
