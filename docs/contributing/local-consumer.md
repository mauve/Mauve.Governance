# Build and verify a local consumer

The [Mauve.Governance Policy](../governance.md) is authoritative in this
repository. Consumer-facing policy, skills, agents and
workflows installed by the tool originate from embedded `src/Mauve.Governance.Templates/templates/`
assets, including `.editorconfig`, `.globalconfig`, `AGENTS.md`, `governance.md` and
`style-guide.md`. Author framework-wide changes in their templates first.
Consumers may edit `.editorconfig` directly; it is a consumer-owned scaffold
and updates preserve its contents. `style-guide.md` has a `BasePath` and
supports inline edits merged with upstream. Other managed assets remain exact
copies and must not be edited directly. Never edit base snapshots or hashes.
`.globalconfig` is an exact-managed Governance analyzer baseline. Matching
`.editorconfig` settings take precedence, but cannot weaken required diagnostics.
An existing unowned `.globalconfig` blocks enrollment or update. Review and
move it out of the repository before retrying; retain any needed additional
settings in `.editorconfig` without lowering required diagnostic severities.
The Governance root
itself is enrolled as a consumer: its `governance.md` and `style-guide.md` are
generated from templates. The canonical policy source is
`src/Mauve.Governance.Templates/templates/docs/governance.md`; `docs/governance.md`
is a framework-only managed copy and is not installed into consumer repositories.
Its root README and
feature documents remain authored in place. The [profile reference](../profiles.md) specifies
what each supported profile does and does not enforce.

The Tool also creates starter `docs/Requirements/README.md`,
`docs/Requirements/Planned/README.md` and `docs/validation-gaps.md`
from templates when missing. Unlike managed files, these are editable
repository documents: the Tool never takes ownership of or overwrites
existing content. The extension drafting guide at `docs/Policies/README.md`
is managed; write individual `POL-*.md` extensions beside it.

| Authored template | Installed here | Ownership |
| --- | --- | --- |
| `src/Mauve.Governance.Templates/templates/governance.md` | `governance.md` | Managed consumer policy. |
| `src/Mauve.Governance.Templates/templates/docs/governance.md` | `docs/governance.md` | Framework-only managed copy of the canonical policy; omitted from consumer bundles. |
| `src/Mauve.Governance.Templates/templates/style-guide.md` | `style-guide.md` | Inline-customizable style guide with authenticated upstream base. |
| `src/Mauve.Governance.Templates/templates/docs/Policies/README.md` | `docs/Policies/README.md` | Managed drafting guide; matches its template. |
| `src/Mauve.Governance.Templates/templates/docs/Requirements/README.md` | `docs/Requirements/README.md` | Editable starter, expanded here for this repository. |
| `src/Mauve.Governance.Templates/templates/docs/Requirements/Planned/README.md` | `docs/Requirements/Planned/README.md` | Editable starter, expanded here for this repository. |
| `src/Mauve.Governance.Templates/templates/docs/validation-gaps.md` | `docs/validation-gaps.md` | Editable starter with this repository's requirement rows. |
| `src/Mauve.Governance.Templates/templates/docs/AGENT_INSTRUCTIONS.md` | `docs/AGENT_INSTRUCTIONS.md` | Editable repository-owned agent instructions, linked from the managed `AGENTS.md`; `validate` requires it to exist. |

## Local-first bootstrap and consumer verification

Mauve.Governance has been published to NuGet. A hosted consumer run is not
currently verified. For local verification, pack the Tool and its Governance
dependencies from this checkout:

```sh
mkdir -p artifacts/local-feed
dotnet pack src/Mauve.Governance.TestResults -c Release -o artifacts/local-feed
dotnet pack src/Mauve.Governance.Traceability -c Release -o artifacts/local-feed
dotnet pack src/Mauve.Governance.Requirements -c Release -o artifacts/local-feed
dotnet pack src/Mauve.Governance.Templates -c Release -o artifacts/local-feed
dotnet pack src/Mauve.Governance.Testing -c Release -o artifacts/local-feed
dotnet pack src/Mauve.Governance.Testing.MSTest -c Release -o artifacts/local-feed
dotnet pack src/Mauve.Governance.Testing.Analyzers -c Release -o artifacts/local-feed
dotnet pack src/Mauve.Governance.Logging.Analyzers -c Release -o artifacts/local-feed
dotnet pack src/Mauve.Governance.Testing.TrxLogger -c Release -o artifacts/local-feed
dotnet pack src/Mauve.Governance.Tool -c Release -o artifacts/local-feed
```

Configure NuGet so Governance packages can only resolve from that feed and
third-party dependencies resolve from NuGet.org. NuGet may use cached
packages without applying source mapping, so also point `NUGET_PACKAGES` (or
`globalPackagesFolder`) at a fresh consumer-local directory:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="governance-local" value="/absolute/path/to/artifacts/local-feed" />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
  </packageSources>
  <packageSourceMapping>
    <packageSource key="governance-local">
      <package pattern="Mauve.Governance.*" />
    </packageSource>
    <packageSource key="nuget.org">
      <package pattern="*" />
    </packageSource>
  </packageSourceMapping>
</configuration>
```

`Directory.Build.props` defines Tool/package-set version `0.21.0` and separate
Templates version `0.32.0`. The ownership manifest records the Templates
`BundleVersion` and rendering `ToolVersion`; the local tool manifest pins the
Tool, not the bundle. Override `GovernanceVersion` and
`GovernanceTemplatesVersion` consistently during restore/build/pack.
The latest published Tool/package-set version is 0.18.0, paired with Templates
0.20.0; Governance 0.21.0 and Templates 0.32.0 are the versions prepared by
this checkout. After Governance 0.21.0 is published, use:

```sh
export NUGET_PACKAGES="$PWD/artifacts/local-governance-cache-$$"
mkdir "$NUGET_PACKAGES"
dotnet tool install Mauve.Governance.Tool --version 0.21.0 \
  --tool-path "$HOME/.dotnet/tools/governance-local" \
  --configfile /path/to/NuGet.Config
"$HOME/.dotnet/tools/governance-local/governance" repo init \
  /path/to/your/repository --profile core --bundle-version 0.32.0
"$HOME/.dotnet/tools/governance-local/governance" repo validate \
  /path/to/your/repository
```

After `init` has installed the consumer's pinned tool manifest, verify that
it restores from the same feed/cache mapping:

```sh
cd /path/to/your/repository
dotnet tool restore --configfile /path/to/NuGet.Config
dotnet tool run governance -- repo validate .
```

If no feed publishes the pinned tool, a consumer can instead run the Tool
from a Governance checkout, using that checkout's pinned SDK; the pinned
tool manifest then cannot restore, so keep hosted validation disabled:

```sh
dotnet run --project /path/to/Mauve.Governance/src/Mauve.Governance.Tool \
  -f net11.0 -c Release -- repo validate /path/to/your/repository
```

`repo init --profile core-requirements` creates any missing
`docs/Requirements/README.md`, `docs/Requirements/Planned/README.md` and
`docs/validation-gaps.md` starters and never overwrites existing files. If
feature documents already exist without both lifecycle READMEs, add the
READMEs first so the documents are validated before enrollment. Review the
generated ownership manifest and diff, and keep editable feature documents
and `docs/validation-gaps.md` outside Governance ownership.

`governance repo validate` reports feature requirement counts, validation
target usage and validation-ledger method counts. Planned work is not
coverage, and ledger counts describe declarations rather than test-run
evidence. Add `--strict-planned` to apply the active section and
per-requirement Security/Acceptance checks to `Planned/` documents (planned
documents still carry no evidence or traceability).

Consumers may edit the create-once `.editorconfig` directly for formatting and
IDE quick-fixes; nested `.editorconfig` files provide path-scoped formatting.
The exact-managed `.globalconfig` supplies required analyzer severities.
Matching EditorConfig settings take precedence over global configuration, but
required Governance severities must not be lowered.

Run the end-to-end synthetic local package consumer from this repository:

```sh
bash tests/verify-local-consumer.sh
```

It packs locally, installs the exact Tool from an isolated local feed and
cache, creates fresh `core` and `core-requirements` MSTest consumers, runs
the packaged analyzer/adapter/TRX logger, imports real TRX, generates
source-only traceability, checks update no-ops, checks editable-file
preservation, and checks negative metadata and logging diagnostics.
Third-party packages still come from NuGet.org. This synthetic fixture is
not acceptance evidence from a product consumer or a hosted run.

The Tool, MSTest/NUnit/xUnit v3 metadata adapters and TRX logger target .NET 10
and 11; xUnit v2 and the shared metadata/analyzer assemblies target
`netstandard2.0`. The end-to-end local-consumer check runs MSTest package
consumers on both `net10.0` and `net11.0`. No earlier consumer framework is
validated by that check. The repository
workflow provisions the baseline .NET 10 SDK/runtime `10.0.404` and then the
consumer SDK pinned in `global.json`. Add
`Mauve.Governance.Testing.Analyzers` and the framework adapter to the test
project; add `Mauve.Governance.Logging.Analyzers` where logging analysis is
wanted. The `.editorconfig`
only configures diagnostics: the consumer must require its own project build
to enforce them.

For a local feed built from this checkout, use this package-reference pattern:

```xml
<ItemGroup>
  <PackageReference Include="MSTest" Version="4.5.1" />
  <PackageReference Include="Mauve.Governance.Testing.MSTest" Version="0.21.0" />
  <PackageReference Include="Mauve.Governance.Testing.Analyzers" Version="0.21.0" />
  <PackageReference Include="Mauve.Governance.Logging.Analyzers" Version="0.21.0" />
  <PackageReference Include="Mauve.Governance.Testing.TrxLogger" Version="0.21.0" />
</ItemGroup>
```

After annotating and running a test, execute the runner logger and evidence
import in the consumer:

```sh
dotnet test tests/Your.Tests.csproj --logger governance-trx \
  --results-directory TestResults
"$HOME/.dotnet/tools/governance-local/governance" evidence test import \
  TestResults/governance-<run-id>.trx \
  --validation-target portable --output artifacts/test-evidence.json
"$HOME/.dotnet/tools/governance-local/governance" evidence source generate . \
  artifacts/traceability.json
```

TRX evidence describes observed outcomes. Generated traceability is
source-only and is not execution evidence. `governance evidence matrix`
produces a report by default; add `--verify` to require passed or validly
waived requirement and feature cells for all configured targets. Verify the actual chosen
consumer's framework, analyzers, restore sources, diagnostics and required
gates separately before claiming product readiness.

## Published/hosted bootstrap

GitHub Packages hosts the public 0.18.0 packages at
`https://nuget.pkg.github.com/mauve/index.json`. Configure an authenticated
source and install the exact `Mauve.Governance.Tool` version using the same
`init --check`, review and `validate` sequence described above. NuGet.org
staging is not a restore feed; its staged packages must be promoted before a
NuGet.org restore can use them. Version 0.18.0 is available on NuGet.org; a
hosted consumer restore remains unverified.

Hosted NuGet-dependent policy checks are disabled unless the Actions variable
`GOVERNANCE_HOSTED_ENABLED` is exactly `true`. Update PR automation is
disabled unless `GOVERNANCE_RELEASE_UPDATES_ENABLED` is exactly `true`;
neither opt-in makes an unpublished package or unverified App operational.
Do not configure or advertise scheduled update PR automation until the
release workflow, GitHub App permissions and a hosted update run have been
verified.

## Existing Governance installation

Use a trusted newer tool to run `governance repo update <repository>
--check`, then `--apply` in a review branch. Known bundle-history manifests
from 0.2.0 through 0.28.0 migrate to the current bundle; edited *owned* files
are replaced in the proposed diff, while any file absent from the old
manifest remains outside Governance ownership. An unknown schema, an
unsupported version, unexpected owned hashes or an unmanaged path
collision blocks migration. Move or reconcile such files explicitly
before trying again; do not delete consumer material automatically.

For an existing six-column `docs/validation-gaps.md`, insert a
`Validation targets` column before `Prerequisites` and rename the former
`Environment / prerequisites` column to `Prerequisites`. Leave the new
column empty for all targets applicable to the requirement, or list its
configured target IDs. Updates preserve the editable ledger, so this
migration must be reviewed and made by the consumer before validation.
Schema-1 and schema-2 test evidence must be reimported from the original
runner-generated TRX with test details and governance metadata, using the
correct `--validation-target` to create schema-3 evidence for the completeness
matrix.

An ungoverned repository has no update workflow or ownership manifest.
No central release can reach it by itself: use the local `init` path above.
`update --check` and `update --apply` reconcile an installed version and
change local files only; they never open a PR. Release discovery and
automated update PRs are deferred pending a verified published feed and
authorized hosted execution. The former `.mauve-governance/update.sh` is
retired: migrations
remove it only when a previous manifest records its ownership.

## Feature lifecycle and scope

Keep active features under `docs/Requirements/` and proposed work under
`docs/Requirements/Planned/`, following the
[feature lifecycle](../Requirements/README.md). Feature documents are
consumer-authored, never overwritten by template reconciliation. The
reusable `Mauve.Governance.Requirements` library validates the document
structure used by the Tool; a Markdown heading inside a code block is
not a policy section. .NET repositories should adopt Central Package
Management and committed lock files. The current `core` gate checks
managed-file integrity, present feature-document structure and
active-requirement/source/ledger declarations; it is **not** the full
policy or observed evidence gate. For run
evidence use metadata-bearing TRX and `governance evidence test import`, not the
source-only traceability index.

The copied `.globalconfig` sets the logging and test-metadata analyzer
diagnostics to errors, but the `core` workflow does not install the analyzer
package or build projects. .NET consumers that need enforcement must install
`Mauve.Governance.Logging.Analyzers` in their projects and require a build
in CI. The distributed style guide is advisory; it does not add a formatting
gate.

Publishing the tool package and release assets, hosting the GitHub App,
and protecting the consumer's required checks are external prerequisites;
the repository currently has no verified public release or hosted PR run.
