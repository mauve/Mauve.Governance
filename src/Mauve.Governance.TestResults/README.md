# Mauve.Governance.TestResults

This library reads metadata-bearing VSTest TRX files and combines their
observed outcomes into a versioned evidence report. Use it when you need to
preserve test-run observations across multiple TRX imports.

Each result must carry feature metadata from the test runner. The library
does not infer missing metadata from test names or a source index. A report
is evidence data, not a signed attestation that a protected environment ran.

For the supported CLI workflow, use `governance evidence test import`.
Install the matching test metadata adapter and the
[Mauve.Governance.Testing.TrxLogger](https://github.com/mauve/Mauve.Governance/blob/main/src/Mauve.Governance.Testing.TrxLogger/README.md)
package to emit metadata-bearing TRX.
This library targets .NET 10.
