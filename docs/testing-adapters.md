# Connect tests to Governance requirements

Mauve.Governance test packages let you connect a test method to the feature
and requirements it covers. A separate TRX logger records metadata reported
by the test runner so the Tool can import the run's actual outcomes.

Choose **one** adapter for each test project:

| Test framework | Adapter package |
| --- | --- |
| MSTest | `Mauve.Governance.Testing.MSTest` |
| xUnit v2 | `Mauve.Governance.Testing.XunitV2` |
| xUnit v3 | `Mauve.Governance.Testing.XunitV3` |
| NUnit | `Mauve.Governance.Testing.NUnit` |

Each adapter depends on the shared `Mauve.Governance.Testing` package and its
matching test framework. Do not combine the xUnit v2 and xUnit v3 adapters in
one project.

## Add test metadata

Add one feature and, when useful, one or more requirements to each test
method. Use the identifiers owned by your repository's feature documents.

```csharp
// MSTest
using Mauve.Governance.Testing;

[TestMethod]
[TestProperty(TestMetadata.Feature, "FEAT-Checkout")]
[TestProperty(TestMetadata.Requirement, "FEAT-Checkout-001")]

// xUnit v2 or v3
[Fact]
[Trait("Feature", "FEAT-Checkout")]
[Trait("Requirement", "FEAT-Checkout-001")]

// NUnit
[Test]
[Property("Feature", "FEAT-Checkout")]
[Property("Requirement", "FEAT-Checkout-001")]
```

The adapters for xUnit v2, xUnit v3, and NUnit also provide `[Feature]` and
`[Requirement]` convenience attributes. MSTest uses its native
`[TestProperty]` attributes. Native and convenience attributes must not
repeat the same metadata.

The owning feature must begin with `FEAT-`. A requirement ID must begin with
its full feature ID followed by a hyphen and a non-empty suffix. For example,
`FEAT-Checkout-001` belongs to `FEAT-Checkout`. Metadata on a class or
assembly is not combined with method-level metadata.

## Check declarations during a build

Install `Mauve.Governance.Testing.Analyzers` in test projects where you want
compiler diagnostics for missing, invalid, duplicate, or cross-feature
metadata. The analyzer runs only when that project builds. To make it a
check, require the build in your CI workflow. The managed `.editorconfig`
does not install the package or build consumer projects.

## Restrict tests to validation targets

Add repeatable `ValidationTarget` metadata when a test applies only to
specific configured targets. Tests without this metadata apply to every
target that applies to their feature.

```csharp
// MSTest
[TestProperty(TestMetadata.ValidationTarget, "portable")]

// xUnit v2/v3
[Trait("ValidationTarget", "portable")]

// NUnit
[Property("ValidationTarget", "portable")]
```

The adapters for xUnit v2/v3 and NUnit also have a
`[ValidationTarget("portable")]` convenience attribute. A target name does
not create or provision an environment. Configure targets in
[`validation-targets.md`](validation-targets.md) and run the test in the
environment that target describes.

An exact target filter selects tests explicitly tagged for that target; it
does not select untagged tests. Run applicable untagged tests separately,
without the target filter. Check the discovered test count: a filter that
selects no tests is not a pass.

## Record actual test outcomes

These commands require a VSTest-enabled test project. Install the matching
runner packages in addition to the Governance adapter:

- MSTest: `MSTest`.
- xUnit v2: `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio`.
- xUnit v3: `xunit.v3`, `Microsoft.NET.Test.Sdk`, and `xunit.runner.visualstudio`.
- NUnit: `Microsoft.NET.Test.Sdk` and `NUnit3TestAdapter`.

The standard VSTest logger can omit test traits from TRX. Install
`Mauve.Governance.Testing.TrxLogger` in the test project and select the
`governance-trx` logger:

```sh
dotnet test path/to/Tests.csproj \
  --logger governance-trx \
  --results-directory TestResults/portable
```

The logger writes TRX files containing metadata the runner reports. It does
not read source code or fill in missing values. The importer fails if a
result lacks valid feature metadata.

For xUnit v3 with the VSTest adapter, build first and invoke VSTest:

```sh
dotnet build path/to/XunitV3.Tests.csproj -c Release
dotnet vstest path/to/bin/Release/net10.0/XunitV3.Tests.dll \
  /Logger:governance-trx \
  /ResultsDirectory:TestResults/portable/xunit-v3
```

The standalone xUnit v3 runner does not load VSTest loggers. Use the assembly
path and target framework produced by your build.

Import each actual TRX file with the target where that run happened:

```sh
governance evidence test import TestResults/portable/governance-run.trx \
  --root . --validation-target portable \
  --output artifacts/test-evidence.json
```

Add more runs to the same report with `--input`:

```sh
governance evidence test import TestResults/portable/another-run.trx \
  --root . --validation-target portable \
  --input artifacts/test-evidence.json \
  --output artifacts/test-evidence.json
```

The report retains the observations from each run. Skipped and not-executed
tests are counted but do not become passes. A source index cannot replace
missing TRX metadata or prove that a test ran.

## Review declarations and outcomes separately

Generate a source-only index to see which tests declare links to requirements:

```sh
governance evidence source generate . artifacts/traceability.json
```

This command scans source; it does not build projects, discover tests, or
run them. See the [traceability guide](traceability.md).

Combine automated and manual evidence in a matrix:

```sh
governance evidence matrix . \
  --automated artifacts/test-evidence.json \
  --output artifacts/matrix.json
```

The command is report-only by default. Add `--verify` to fail when required
target evidence is missing or does not meet the configured acceptance rules.
The [validation-target guide](validation-targets.md) explains the catalog,
ledger, manual observations, and known test-case matching limits.
