# Mauve.Governance.Testing

This package contains shared names for test metadata used by the
Mauve.Governance adapters. It is normally installed as a dependency of one
framework adapter rather than used on its own.

Choose one adapter for each test project:

- `Mauve.Governance.Testing.MSTest`
- `Mauve.Governance.Testing.XunitV2`
- `Mauve.Governance.Testing.XunitV3`
- `Mauve.Governance.Testing.NUnit`

Mark each test method with one or more owning features and matching requirements.
Install `Mauve.Governance.Testing.Analyzers` separately to check declarations
at compile time. See the
[test metadata guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/testing-adapters.md).
This package targets `netstandard2.0`.
