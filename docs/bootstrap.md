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

`--apply` changes only manifest-owned files. Review the resulting diff and
submit it through your normal pull-request process. This local command does
not open a pull request. The hosted updater is opt-in and its hosted behavior
must be verified separately.

For framework contributors who need to test an unpublished Tool and bundle,
see the [local consumer procedure](contributing/local-consumer.md).
