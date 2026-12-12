# Governance profiles

A profile selects the checks and starter files that Mauve.Governance installs
for a repository. It does not make every rule in the Governance policy
enforceable.

## Choose a profile

Choose `core` when you want the standard managed files and baseline checks
without making feature documents a required part of your repository. If
`docs/Requirements/` exists, `core` still checks supported feature-document
structure and metadata.

Choose `core-requirements` when your team will describe and maintain work
through feature documents. It requires the active and planned
feature-document lifecycle layout, so missing lifecycle files cause
validation to fail.

The profiles have the same baseline checks. The difference is whether the
feature-document lifecycle is optional (`core`) or required
(`core-requirements`).

Both profiles use the same managed-file and declaration checks. To enroll,
pass the exact bundle version compatible with your installed Tool:

```sh
governance repo init . --profile core --bundle-version <bundle-version>
```

The [enrollment guide](bootstrap.md) explains preview, collisions, and updates.

## Checks provided today

| Operation | Current behavior |
| --- | --- |
| `init` | Requires an explicit supported profile. Stops if a managed path collides with an unowned file. |
| `update` | Reconciles only files listed in the ownership manifest. It does not adopt unrelated files or open a pull request. |
| `validate` | Checks the profile, manifest and managed-file hashes, plus supported feature-document and active-requirement declaration checks. |
| Installed workflow | Framework CI builds the Tool from source. Consumer-hosted validation is opt-in and needs the pinned Tool from an approved package feed. |

With `core`, feature-document validation is conditional on
`docs/Requirements/` being present. With `core-requirements`, both
`docs/Requirements/README.md` and
`docs/Requirements/Planned/README.md` must be present; removing either
required lifecycle file makes validation fail. Under either profile, active
requirements can be checked against source declarations and the editable
validation ledger.

The editable lifecycle READMEs, validation ledger and `.editorconfig` are
starter files, not managed copies. The Tool creates them when absent and does
not overwrite consumer edits. The files listed in `.mauve-governance/manifest.json`
are managed instead; review proposed changes to those files. `.globalconfig`
is exact-managed and contains the required analyzer baseline.
Entries with `BasePath` allow inline consumer edits and three-way updates.
Other entries remain exact-managed. Both profiles scan known configuration
inputs for explicit weakening of Governance severities. Style-guide
validation protects its structural policy boundary, not the semantics of
every sentence.

## Checks not included

Neither profile is a complete policy validator. In particular, the profiles
do not:

- build every consumer project or automatically run consumer analyzers;
- verify that declared tests were discovered or passed;
- establish signed or protected test-run provenance;
- validate all workflow pins, dependencies, licenses, SBOMs, or attestations;
- enforce every logging, diagnostic-catalog, architecture, or performance
  rule described in policy; or
- verify that hosted update automation or Copilot review has succeeded.

The source-only index and editable ledger describe declared validation
methods. TRX files record runner outcomes. A disabled hosted job is not a
passing check. Use `governance repo doctor <repository>` to see the
capabilities reported for an enrolled repository.

## Profiles that are not available

Only `core` and `core-requirements` are supported profile names. Optional
policy modules and product-specific profiles are proposals, not selectable
features. Do not invent a profile name or a JSON profile file; the Tool
rejects unknown profiles.
