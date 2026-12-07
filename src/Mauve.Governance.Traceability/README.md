# Mauve.Governance.Traceability

This library scans C# source and builds an index of declared test-to-feature,
requirement, and validation-target metadata. It does not build projects,
discover tests in a runner, or execute tests.

Use the index to review which source tests claim to cover a requirement.
Dynamic test data and unsupported custom metadata may not be identifiable.
An index therefore cannot prove that a test ran or passed.

The Governance Tool provides the standard workflow:

```sh
governance evidence source generate . artifacts/traceability.json
```

See the [traceability guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/traceability.md)
for the supported annotations and evidence boundaries.
This library targets .NET 10.
