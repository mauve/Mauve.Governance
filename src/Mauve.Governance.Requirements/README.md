# Mauve.Governance.Requirements

This library validates the structure and identifiers in Mauve.Governance
feature documents. Use it when building a tool that needs the same bounded
document checks as the Governance Tool.

The library does not decide whether a feature is true, whether its tests
passed, or whether the complete Governance policy is enforced. Those checks
require implementation and a required gate in the repository.

This package targets .NET 10. For the standard repository workflow, use
`Mauve.Governance.Tool` and see the
[profile guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/profiles.md).
The library targets .NET 10.
