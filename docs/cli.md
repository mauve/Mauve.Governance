# Command-line reference

Run `governance --help` to list command groups. Run
`governance <group> <command> --help` for the options accepted by a command.
Run `governance --version` to print the Tool package version.
Run `governance version --require '>=0.19.0,!0.20.0'` to fail unless it
matches every comparison. Three-part release versions and `=`, `!`, `!=`,
`<`, `<=`, `>` and `>=` operators are supported; no operator means equality.
Paths may be relative to the current directory or absolute.

## Repository commands

| Command | Syntax | What it does |
| --- | --- | --- |
| `repo init` | `<root> --profile <name> --bundle-version <version> [--check]` | Preview or install a supported profile and its managed files. |
| `repo update` | `<root> (--check \| --apply) [--use-source-tool] [--conflict-output <new-external-directory>] [--resolution <target>=<resolved-file>...]` | Reconcile exact assets and merge customizable targets. |
| `repo validate` | `<root> [--strict-planned] [--language-version <version>] [--define <symbol>...]` | Check manifest integrity and supported repository declarations. |
| `repo doctor` | `<root> [--language-version <version>] [--define <symbol>...]` | Show available checks and known capability limits. |
| `repo upgrade` | `<root> [--from-running-tool]` | Prepare an update from a trusted release for a configured workflow. |

`repo validate` is not full policy validation. `repo update --apply` edits
local files; it does not create a pull request.

For the framework checkout, `repo update --use-source-tool` records
`ToolSource: checkout` and removes the unchanged owned local tool manifest.
The checkout must contain the Tool project. Later updates keep that choice;
`repo upgrade` rejects it because it installs packaged tools. Consumer
enrollment continues to pin a packaged Tool.

Entries with `BasePath` are directly editable without a record command.
Do not edit their upstream snapshots or manifest hashes. `--check` and
validation do not export artifacts or modify files. On conflict, `--apply`
writes no repository files; `--conflict-output` optionally exports `conflicts.json`
and fingerprint directories containing `path.json`, `base.txt`, `local.txt`,
`upstream.txt` and `inputs.sha256`. The directory must be new and outside the
repository. Treat these artifacts as repository-confidential content.
Write `resolved.txt` beside its unmodified `inputs.sha256`, then repeat the
update with `--resolution style-guide.md=/external/fingerprint/resolved.txt`.
Repeat the option for multiple conflicts. Bindings detect stale inputs, not
human approval. Review resolutions and run `repo validate` before accepting them.
Updates roll back handled write failures; they are not power-loss-safe transactions.
The hosted updater uses `GOVERNANCE_CONFLICT_OUTPUT` for conflict artifact export.
Its bootstrap verifies the released Tool package's GitHub digest and installs it
outside the checkout before invoking `repo upgrade --from-running-tool`.
This option applies, validates and stages using the running Tool's catalog and
manifest reader; it does not discover or authenticate a release itself.
Only invoke it from an independently trusted Tool. `GITHUB_OUTPUT` is required.
See [first-upgrade migration](bootstrap.md#upgrade-an-older-hosted-updater).

Successful validation reports the installed template version, active and
planned feature requirement counts, requirement usage by configured target,
and validation-ledger row counts by method. Planned features are never
execution evidence, and ledger method counts describe declarations rather
than test-run outcomes. `--strict-planned` applies active-document checks to
planned documents but does not change their evidence status.

## Evidence commands

| Command | Syntax | What it does |
| --- | --- | --- |
| `evidence source generate` | `<root> <output> [--check] [--language-version <version>] [--define <symbol>...]` | Index test metadata declared in source. It does not run tests. |
| `evidence source diff` | `<base> <head> [--base-root <root>] [--head-root <root>]` | Compare source indexes and print a Markdown declaration diff. |
| `evidence test import` | `<trx>... --validation-target <id> --output <report> [--input <report>]` | Import runner outcomes from metadata-bearing TRX files. |
| `evidence matrix` | `<root> --output <report> [--automated <report>] [--manual <report>] [--procedure <report>] [--verify]` | Combine evidence for configured targets. It is report-only unless `--verify` is used. |

Source indexes describe declarations, not executed tests. TRX reports contain
observed runner outcomes but are not signed attestations. Give every imported
TRX file the validation target where it actually ran.
`evidence source generate` also prints a Markdown report of declared test
method counts per referenced feature and requirement; it does not list
requirements with no source declarations.
The source diff compares test identity, framework, path, feature,
requirements, cases and validation targets; a diff is not test-run evidence.
Optional repository roots supply validated feature and requirement titles;
head titles take precedence, then base titles. Missing titles are labeled
unavailable, as are conflicting feature titles in the preferred lifecycle.
The per-requirement counts describe test links, so one test can
appear in multiple rows; a moved link is removed from one row and added to
another, while the summary counts that test once as modified.

## Maintainer commands

These commands support package release work. They are not repository
enrollment commands.

| Command | Syntax | What it does |
| --- | --- | --- |
| `maintainer release notes` | `<root> <tag> [--changelog <path>] [--output <path>]` | Validate a tag and extract its changelog section. |
| `maintainer release evidence` | `<directory> --cache <path> --manifest <path> --version <version> --name <name> --repository <url>` | Create license and SPDX evidence for a package release. |
| `maintainer packages verify` | `<directory> <version> <manifest>` | Compare package files and metadata with the release manifest. |

See the [contributor release procedure](contributing/release-process.md)
before using maintainer commands.
