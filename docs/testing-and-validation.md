# Test and validate a governed repository

Use this workflow to decide how each active requirement will be checked,
collect the results, and review the remaining gaps. It applies to an enrolled
repository with feature documents. The `core` profile does not require feature
documents; see [profiles](profiles.md) before choosing a profile.

## Understand the pieces

| Piece | Question it answers |
| --- | --- |
| Requirement and targets | What needs to be true, and in which environments? |
| Validation method in `docs/validation-gaps.md` | What test, procedure, gap, or waiver has the team declared for it? |
| Test or procedure run | What was actually done on a particular target? |
| Evidence report | What outcome and provenance did the supplied run or observation report? |
| Matrix | How do declarations, applicable targets, source tests, and supplied observations fit together? |

A method is a plan, not a result. The source index describes test
declarations, not execution. A waiver accepts a gap; it is not a pass.
The matrix is a report by default, not an automatic release gate.

## 1. Choose targets and methods

From the repository root, edit your own `docs/validation-targets.md`. Keep
`portable` and add a target for each required environment, with its
prerequisites. A target name does not create that environment. Features and
requirements can narrow their target lists; otherwise all configured
targets apply. See [target configuration](validation-targets.md#configure-targets).

Edit your repository's `docs/validation-gaps.md`, which is an editable
starter, not a run report. Add a row for every active requirement and one
row per method. Use the existing table's exact column headings. Each row
needs an owner. List comma-separated target IDs, or leave the target cell
empty for every target applicable to that requirement.

| Method | When to use it |
| --- | --- |
| `missing` | A check is not yet available. Describe the gap in the last column. A missing-only method does not satisfy the declaration check. |
| `manual` | A person follows a documented procedure. Put its repository-local path in **Evidence or procedure**. |
| `portable automated` | An automated check runs without a special environment. Identify the test or repository-local procedure. |
| `environment-gated automated` | A check needs a particular environment or other prerequisites. Identify the test or procedure and fill in **Prerequisites**. |
| `waived` | An approved, time-limited gap is accepted. Set **Owner** and use `approver: Name; reason: Explanation; expiry: YYYY-MM-DD` in the last column. |

For example, after creating the indicated files, these rows declare two
different checks for the same active requirement and target:

| Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
| --- | --- | --- | --- | --- | --- | --- |
| FEAT-Example-001 | manual | `procedures/check.md` | Example team | `portable` |  |  |
| FEAT-Example-001 | portable automated | `tests/check.sh` | Example team | `portable` |  |  |

Replace the example IDs, paths, and owners with your own. For each
requirement and applicable target, the declaration check needs a linked C#
source test, a valid repository-local alternative procedure, or an unexpired
waiver, as well as a non-missing ledger method. An alternative portable
automated procedure must be a supported script file, such as `.sh` or
`.py`. Multiple methods remain separate obligations; a successful test does
not automatically complete a manual procedure.

Run `governance repo validate .` to check supported declarations and managed
files. A declaration check does not run tests or check all policy rules.
For a separate view of source test links, use
`governance evidence source generate . artifacts/traceability.json`; see
[source traceability](traceability.md).

## 2. Run tests and import TRX

Add feature and requirement metadata to each test, and target metadata if
the test is restricted to particular targets. Configure the matching test
adapter and runner first; see [test metadata and TRX](testing-adapters.md)
for framework-specific setup, including MTP and xUnit v3.

Run tests in the actual target environment. For a VSTest-enabled project
with the Governance TRX logger installed:

```sh
dotnet test path/to/Tests.csproj --logger governance-trx \
  --results-directory TestResults/portable
```

Use the TRX filename actually produced by the runner in the import command:

```sh
governance evidence test import TestResults/portable/governance-run.trx \
  --root . --validation-target portable \
  --output artifacts/portable.json
```

Repeat for other runs and targets, using the target where each run actually
happened. Use `--input` to add runs to an existing report or supply multiple
reports to the matrix. Target-filtered runs exclude untagged tests: run
those separately, and check that the runner discovered tests. Skipped or
not-executed tests are not passes.

## 3. Record other observations

For a manual check, have the operator follow the declared procedure and
record the actual result, version, time and artifact. For an automated
non-C# procedure, run the declared procedure on its target and record its
actual result and artifact. Use distinct observation IDs; repeated IDs must
not describe conflicting observations.

The [observation examples](validation-targets.md#add-manual-or-procedure-evidence)
show the two different JSON schemas. Save the manual report as
`artifacts/manual.json` and the automated procedure report as
`artifacts/procedure.json`. Their requirement, target and procedure must
match the corresponding applicable ledger row. Substitute the actual
procedure paths, timestamps, artifacts and outcomes; example `Passed`
values are not evidence of your run.

## 4. Build and interpret the matrix

Supply only the reports you actually collected. This example includes all
three kinds; omit an option if that kind was not collected:

```sh
governance evidence matrix . \
  --automated artifacts/portable.json \
  --manual artifacts/manual.json \
  --procedure artifacts/procedure.json \
  --output artifacts/matrix.json
```

Repeat each input option to include multiple reports. `--automated` takes
imported TRX evidence, `--manual` takes manual observations, and `--procedure`
takes automated procedure observations. The matrix reads source and the
ledger from the repository; it does not take a source index as run evidence.
Inspect the JSON cells for each requirement and target, their `observedStatus`,
methods, observations, missing procedures and test completeness, then review
the feature-target results.

`Passed` reflects the supplied evidence and completeness rules. `Waived`
is accepted but is not a test pass. `Missing`, `ManualPending`,
`Incomplete`, `NotObserved`, `Unavailable`, `Failed`, `Mixed`, or
`Indeterminate` need investigation; a skipped check is not a pass, and a
later pass does not erase an earlier failure. A configured target with no
applicable feature cannot satisfy verification.

Add `--verify` to the same command if you want it to fail unless every
configured target is represented and every applicable requirement-target
and feature-target result is `Passed` or validly `Waived`. Choose and require
that command in your own gate if appropriate; generating a matrix alone
does not enforce it. See [matrix details and limits](validation-targets.md#build-and-verify-a-matrix).

Keep the original runner and procedure artifacts for review. Reports describe
their inputs; they do not prove the identity, machine, or protected environment
that produced them. A local or synthetic run is not protected hosted evidence,
and an unverified or disabled hosted workflow is not a passing hosted run.
Dynamic test data and some runner identities cannot be fully matched to source;
review those limitations and unmatched observations before treating the
matrix as exhaustive.
