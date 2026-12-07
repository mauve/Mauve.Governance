# Mauve.Governance.Tool

The `governance` command enrolls repositories in a supported Governance
profile, checks managed files and selected declarations, and works with
test-evidence reports. It does not enforce the complete Governance policy.

## Install

Install a Tool version listed as available in the
[release guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/release.md):

```sh
dotnet tool install --global Mauve.Governance.Tool --version <tool-version>
governance --help
```

The Templates bundle has a separate version. Use the compatible bundle
version from the same release when running `governance repo init`.

## Common commands

```sh
governance repo init . --profile core --bundle-version <bundle-version>
governance repo validate .
governance repo doctor .
governance evidence source generate . artifacts/traceability.json
```

`repo validate` checks the selected profile, not every rule in the policy.
`evidence source generate` reports source declarations, not executed tests.

See the [user guides](https://github.com/mauve/Mauve.Governance/tree/main/docs)
for enrollment, profiles, test metadata, TRX results and evidence matrices.
The Tool targets .NET 10 and .NET 11.
