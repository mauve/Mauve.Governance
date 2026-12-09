# Enroll a repository

Enrollment adds the selected Mauve.Governance bundle to a repository. The
Tool records which files it owns so later updates can check or replace those
files without adopting or overwriting unrelated files.

## Before you start

1. Install a Tool version that is available from a package feed you trust.
   The [release guide](release.md) explains how to check availability.
2. Choose `core` or `core-requirements`. See
   [what each profile checks](profiles.md).
3. Use the exact Templates bundle version supported by that Tool release.
   The Tool and Templates versions are separate.

## Preview and enroll

Preview the files that enrollment would create:

```sh
governance repo init . --profile core \
  --bundle-version <bundle-version> --check
```

Review the preview, then run the same command without `--check`:

```sh
governance repo init . --profile core \
  --bundle-version <bundle-version>
```

Replace `.` with the repository path if you are running the command
elsewhere. Use `core-requirements` if the repository must keep the required
feature-lifecycle documents.

Enrollment stops if a managed path already contains a file that Governance
does not own. Review that collision rather than moving it into the manifest.
After enrollment, inspect the changes and run:

```sh
governance repo validate .
```

Validation checks the selected profile. It is not a full policy audit and
does not build all consumer projects or prove that tests ran.

## Update managed files

Check for changes before applying them:

```sh
governance repo update . --check
governance repo update . --apply
```

`--apply` reconciles owned files and creates missing editable starters. Review the resulting diff and
submit it through your normal pull-request process. This local command does
not open a pull request. The hosted updater is opt-in and its hosted behavior
must be verified separately.

Edit `.editorconfig` and `style-guide.md` inline after enrollment. Their
manifest entries have `BasePath`; never edit those snapshots. Updates merge
consumer edits with upstream changes and stop before writing if a conflict
exists. See [conflict options](cli.md) and the `governance-update-resolver` agent.
Exact-managed policies and workflows still reject drift during validation.
Use `.globalconfig` for additive analyzer settings; matching `.editorconfig`
settings take precedence. Neither inline edits nor companions may weaken
required Governance diagnostic severities or policy.
Modified legacy targets with no recoverable authentic base require manual
reconciliation before migration; the Tool does not fabricate old text.

For framework contributors who need to test an unpublished Tool and bundle,
see the [local consumer procedure](contributing/local-consumer.md).

## Upgrade an older hosted updater

The hosted workflow bootstraps a digest-verified released Tool outside the
checkout. That new process owns application, manifest reading, staging and
workflow outputs. It does not resume an older Tool after changing the manifest.

Existing schema-2 workflows still invoke their installed Tool. They cannot
bootstrap this change by themselves: the old caller rejects schema 3 after its
child updates files. Before enabling the first schema-3 hosted update, install
a schema-3-capable Tool from a verified release or approved feed into an
external tool directory. From a clean consumer checkout, run that new executable:

```sh
GITHUB_OUTPUT=/external/new-output.txt \
  /external/tool/governance repo upgrade . --from-running-tool
```

Review the staged migration, including the replacement update workflow, and
submit a normal PR. Do not invoke the old pinned `repo upgrade` for this
transition. The option trusts the running executable; it is not release
verification. Later scheduled updates use the installed bootstrap.
