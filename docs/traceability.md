# Source-only test traceability

For the full workflow from selecting a method to interpreting a matrix, see
[testing and validation](testing-and-validation.md).

Source traceability lists test methods that declare links to a feature,
requirement, or validation target. Use it to review those declarations. It
does not run tests or prove that a runner discovered them.

## Generate an index

From the repository root, run:

```sh
governance evidence source generate . artifacts/traceability.json
```

The first path is the source directory to scan. The second is the output path,
relative to your current directory. The scanner reads C# source and ignores
build-output and version-control directories. It does not build projects,
load assemblies, or invoke a test runner.

The command fails on invalid or ambiguous annotations rather than writing a
partial index. A successful schema-2 index contains test identities, source paths, framework
information, declared features, feature/requirement link pairs, validation
targets, and supported static test-case descriptions. The `features` and
`requirementLinks` arrays augment the legacy `feature` and `requirements`
fields; consumers should use the paired links when present. It does not include
line numbers.

To compare the generated index with an existing file without changing it,
use `--check`:

```sh
governance evidence source generate . artifacts/traceability.json --check
```

The command exits with an error if the file is missing or stale.

## Read the results carefully

The index answers: “Which source tests say they cover this requirement?”
It does not answer whether:

- the test was discovered by the runner;
- the test ran or passed;
- dynamic test data was fully enumerated; or
- a protected or hosted environment was used.

Dynamic data, custom-derived metadata attributes, and some parameterized
test identities may not be matchable. A source link alone does not establish
that a test adequately verifies the requirement.

For actual outcomes, run tests with the Governance TRX logger and import
their TRX files separately:

```sh
governance evidence test import TestResults/run.trx \
  --root . --validation-target portable \
  --output artifacts/test-evidence.json
```

The TRX must contain metadata supplied by the runner. The importer does not
fill missing metadata from this index. See
[test metadata and TRX results](testing-adapters.md).

## Use with requirements

`governance repo validate` checks declared feature/requirement pairs against
known active and planned requirements and the repository's editable validation
ledger. Planned links remain visible in the source index but do not satisfy
active requirement coverage. Unknown IDs and pairs that disagree with the
documented owner fail with the source test location. An active requirement
without a C# source link needs an allowed repository-local alternative
procedure or a valid waiver. A declaration is not a test result; use an
evidence report or matrix to review actual outcomes.

The index can be generated during review or kept as a CI artifact. Commit it
only if your repository has a reason to maintain a checked-in snapshot.
