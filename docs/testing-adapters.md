# Test metadata adapters

Install **one** of `Mauve.Governance.Testing.MSTest`,
`Mauve.Governance.Testing.XunitV2`,
`Mauve.Governance.Testing.XunitV3`, or
`Mauve.Governance.Testing.NUnit` in each test project. Each package depends on
its matching framework and the common `Mauve.Governance.Testing` vocabulary;
the v2/v3 packages must not be combined in one test project. Install
`Mauve.Governance.Testing.Analyzers` separately to check test metadata at
compile time. Consumers should pin their chosen package and runner versions in
`Directory.Packages.props` using NuGet Central Package Management. The
framework packages expose `Metadata.Feature` and
`Metadata.Requirement` constants. xUnit v2, xUnit v3 and NUnit additionally
offer `[Feature("FEAT-Checkout")]` and repeatable
`[Requirement("FEAT-Checkout-001")]` annotations in their respective adapter
namespaces. They add metadata to ordinary `[Fact]`/`[Theory]` or
`[Test]`/`[TestCase]` methods; they do not replace test-discovery attributes.
The packages include XML documentation with copyable examples on these
constants and convenience attributes.
Native and convenience annotations can coexist, but must not assign the same
feature or requirement twice.

Annotate each test **method** with one owning feature and zero or more
distinct requirements of that feature:

```csharp
// MSTest
[TestMethod]
[TestProperty(Metadata.Feature, "FEAT-Checkout")]
[TestProperty(Metadata.Requirement, "FEAT-Checkout-001")]

// xUnit v2 and v3
[Fact]
[Trait(Metadata.Feature, "FEAT-Checkout")]
[Trait(Metadata.Requirement, "FEAT-Checkout-001")]

// NUnit
[Test]
[Property(Metadata.Feature, "FEAT-Checkout")]
[Property(Metadata.Requirement, "FEAT-Checkout-001")]

// xUnit v2/v3 or NUnit convenience form (import the matching adapter namespace)
[Fact] // use [Test] for NUnit
[Feature("FEAT-Checkout")]
[Requirement("FEAT-Checkout-001")]
```

Use the `Metadata` type from the framework-specific package. MSTest 4.5.1
allows subclassing `TestPropertyAttribute`, but the pinned adapter did not
expose the subclass's metadata to `Requirement` filtering. **Use MSTest's
native `[TestProperty]` only**; MSTest convenience attributes are deliberately
not shipped. xUnit v2's native `TraitAttribute` is sealed, so its wrappers
implement `ITraitAttribute` and use registered `ITraitDiscoverer`s; xUnit v3
and NUnit wrappers derive from their native trait/property attributes.
The analyzer
reports `MGTEST001` (missing feature), `MGTEST002` (invalid feature),
`MGTEST003` (invalid or cross-feature requirement) and `MGTEST004`
(duplicate metadata). `MGTEST005` reports invalid validation-target IDs.
Identifiers use ASCII letters/digits and
internal `-`, `_` or `.`; features begin `FEAT-`, and requirement IDs begin
with the **entire owning feature** plus `-` and a nonempty identifier. Neither
namespace nor numeric width is fixed. Inherited framework test attributes and
native property attributes with two string constructor arguments are
recognized, as are the shipped one-argument convenience attributes.
Only method-level metadata is checked; class/assembly metadata is not
combined with method-level values.

The adapters also expose repeatable `ValidationTarget` metadata and, except
for MSTest, convenience attributes. The source index records these
restrictions, while the TRX importer requires the actual run target separately.

## Running tests for a validation target

First configure the target in [`docs/validation-targets.md`](validation-targets.md)
and arrange for the test process to run in that actual runtime, architecture,
cloud or other environment. A target name is a declaration: neither the
metadata nor `--validation-target` provisions an environment or skips tests.

Mark tests that have specific requirements with one attribute per applicable
target, using the matching adapter namespace:

```csharp
// MSTest
[TestProperty(Metadata.ValidationTarget, "portable")]
[TestProperty(Metadata.ValidationTarget, "dotnet11")]

// xUnit v2 and xUnit v3
[Trait(Metadata.ValidationTarget, "portable")]
[Trait(Metadata.ValidationTarget, "dotnet11")]

// NUnit
[Property(Metadata.ValidationTarget, "portable")]
[Property(Metadata.ValidationTarget, "dotnet11")]

// xUnit v2/v3 or NUnit convenience form
[ValidationTarget("portable")]
[ValidationTarget("dotnet11")]
```

Add these to ordinary test methods alongside their Feature and Requirement
metadata. Tests without `ValidationTarget` apply to **all** targets applicable
to their feature. An exact target filter selects only tests explicitly tagged
with that target; it **does not select unannotated tests**. Governance does not
currently provide a runner filter that automatically combines both groups.
To run all applicable tests, run unrestricted tests separately without a
target filter, and also run explicitly tagged tests for the selected target.
Include only tests whose owning features apply to that target. For example,
keep applicable unrestricted tests in a separate project and run that project
unfiltered. If a mixed project cannot safely run unfiltered on a target,
arrange an equivalent consumer-specific selection or split the project; do
not assume the commands below cover its unrestricted tests.

Install `Mauve.Governance.Testing.TrxLogger` in each project. Use a VSTest
runner setup: MSTest's `MSTest` package; xUnit v2's
`Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio`; NUnit's
`Microsoft.NET.Test.Sdk` and `NUnit3TestAdapter`; or xUnit v3's
`Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio` alongside `xunit.v3`.
Run these commands on the machine or deployment that satisfies `portable`.
Replace the project paths and target as appropriate. These filtered examples
run **only explicitly tagged** tests:

```sh
# MSTest
dotnet test path/to/MSTest.Tests.csproj --filter 'ValidationTarget=portable' \
  --logger governance-trx --results-directory TestResults/portable/mstest

# xUnit v2
dotnet test path/to/XunitV2.Tests.csproj --filter 'ValidationTarget=portable' \
  --logger governance-trx --results-directory TestResults/portable/xunit-v2

# NUnit
dotnet test path/to/NUnit.Tests.csproj --filter 'ValidationTarget=portable' \
  --logger governance-trx --results-directory TestResults/portable/nunit

# xUnit v3: build its VSTest-enabled project and use the VSTest adapter
dotnet build path/to/XunitV3.Tests.csproj -c Release
dotnet vstest path/to/bin/Release/net10.0/XunitV3.Tests.dll \
  '/TestCaseFilter:ValidationTarget=portable' /Logger:governance-trx \
  '/ResultsDirectory:TestResults/portable/xunit-v3'
```

For xUnit v3, use the actual assembly path and target framework produced by
the build, with its VSTest adapter installed. Its standalone runner supports
`-trait 'ValidationTarget=portable'`, but does not load the VSTest logger.
Run any unrestricted test project with the same framework's command **without**
the filter and with a separate results directory. Check the discovered
test count and emitted TRX: a filter matching zero tests is not a pass, and
a successful filtered run does not prove that unrestricted tests ran.

Import the actual emitted `governance-*.trx` paths, not guessed test
metadata. For example, replace the filename below with the MSTest run file:

```sh
governance evidence test import TestResults/portable/mstest/governance-RUN-ID.trx \
  --root . --validation-target portable --output artifacts/test-evidence.json
```

Import each additional run using `--input artifacts/test-evidence.json` and
the same `--output`. Supply its actual configured `--validation-target`,
including for unrestricted-test runs; do not label a run as a target it did
not execute on. Finally, run `governance evidence matrix . --automated
artifacts/test-evidence.json --output artifacts/matrix.json`. Add `--verify`
to fail on unacceptable matrix results; without it the command is report-only.
See the [target guide](validation-targets.md) for manual
and automated-procedure evidence, completeness and case-matching limits.

Install `Mauve.Governance.Logging.Analyzers` separately for `MGLOG001`
(event ID) and `MGLOG002` (message template) on supported
Microsoft.Extensions.Logging calls at Information, Warning, Error and
Critical. Use a constant structured template and a nonzero constant
numeric event ID; Error and Critical IDs additionally need entries in
the repository's troubleshooting catalog. These checks require the
logging analyzer package to be installed in the relevant projects and a required
build gate. The installed `core` governance workflow runs neither a
consumer build nor a diagnostic-catalog validator.

Verified selections with these fixtures: `dotnet test
tests/Mauve.Governance.Testing.MSTest.Tests --filter
'Requirement=FEAT-Payments-02'` (likewise XunitV2 and NUnit). For convenience
tests use `Requirement=FEAT-Payments-04` with xUnit v2/NUnit, or
`-trait 'Requirement=FEAT-Payments-04'` with xUnit v3. For xUnit v3
use `dotnet run --project tests/Mauve.Governance.Testing.XunitV3.Tests --
-trait 'Requirement=FEAT-Payments-02'`; v3 test projects are executables and
their current Microsoft.Testing.Platform integration does not support the
VSTest-target `dotnet test Mauve.Governance.slnx` on the .NET 10 SDK.
Run `bash tests/verify-metadata-filters.sh` to assert exactly one selected test
per framework; unlike `dotnet test` alone, this fails if a filter matches no
tests.

**Run evidence:** Stock TRX loggers omit `Feature` and `Requirement` from the
pinned runners' `UnitTest` records. The separately packable
`Mauve.Governance.Testing.TrxLogger` instead emits runner-provided traits:
`dotnet test <project> --logger governance-trx` for MSTest, xUnit v2 and
NUnit. For xUnit v3, build the project with its VSTest adapter, then use
`dotnet vstest <test-assembly.dll> /Logger:governance-trx`; the standalone
in-process runner does not load VSTest loggers. See the
[logger instructions](../src/Mauve.Governance.Testing.TrxLogger/README.md).
The [real fixture verifier](../tests/verify-trx-metadata.sh) imports 11
results from four actual TRX files. The
[outcome verifier](../tests/verify-trx-outcomes.sh) checks eight real runs
with parameterized passes/failures and skips across all four frameworks.
Never infer run evidence from source names or fill missing metadata from
the static index.
