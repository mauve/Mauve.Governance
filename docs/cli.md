# Command-line reference

Run `governance --help` to list command groups. Run
`governance <group> <command> --help` for the options accepted by a command.
Paths may be relative to the current directory or absolute.

## Repository commands

| Command | Syntax | What it does |
| --- | --- | --- |
| `repo init` | `<root> --profile <name> --bundle-version <version> [--check]` | Preview or install a supported profile and its managed files. |
| `repo update` | `<root> (--check \| --apply) [--use-source-tool]` | Check for drift or reconcile files already owned by the manifest. |
| `repo validate` | `<root> [--strict-planned] [--language-version <version>] [--define <symbol>...]` | Check manifest integrity and supported repository declarations. |
| `repo doctor` | `<root> [--language-version <version>] [--define <symbol>...]` | Show available checks and known capability limits. |
| `repo upgrade` | `<root>` | Prepare an update from a trusted release for a configured workflow. |

`repo validate` is not full policy validation. `repo update --apply` edits
local files; it does not create a pull request.

For the framework checkout, `repo update --use-source-tool` records
`ToolSource: checkout` and removes the unchanged owned local tool manifest.
The checkout must contain the Tool project. Later updates keep that choice;
`repo upgrade` rejects it because it installs packaged tools. Consumer
enrollment continues to pin a packaged Tool.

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
| `evidence test import` | `<trx>... --validation-target <id> --output <report> [--input <report>]` | Import runner outcomes from metadata-bearing TRX files. |
| `evidence matrix` | `<root> --output <report> [--automated <report>] [--manual <report>] [--procedure <report>] [--verify]` | Combine evidence for configured targets. It is report-only unless `--verify` is used. |

Source indexes describe declarations, not executed tests. TRX reports contain
observed runner outcomes but are not signed attestations. Give every imported
TRX file the validation target where it actually ran.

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
