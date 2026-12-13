# FEAT-03: Test metadata and source-only traceability

## Status

**PARTIAL**. Framework-specific test annotations and their analyzer,
source-only traceability and a VSTest metadata-bearing TRX logger are
implemented. Real runner TRX from all four adapters is verified locally.
Both consumer profiles enforce source/ledger declaration validation through
`validate`. Local-only consumers execute it locally; feed-dependent hosted
consumer jobs require explicit opt-in. Observed protected evidence remains
separate work.

## Capability

Identify one or more owning features and their requirement links on test
methods without replacing native test discovery, and enumerate declared tests
in a deterministic source-only index without pretending they ran.

## Context

MSTest, xUnit v2, xUnit v3 and NUnit expose different attribute APIs. Their
native annotations and verified convenience forms share one metadata
vocabulary. A static index is a planning/traceability aid, not run evidence.
Project-scoped parsing uses declared language versions, target frameworks,
preprocessor constants and supported package-generated test-framework usings
when they are statically resolvable; explicit CLI overrides support loose
sources and exceptional consumers.

## Requirements

### FEAT-03-001 - Portable test metadata analysis

Native and supported convenience annotations MUST identify one or more
distinct owning features and zero or more distinct requirement links per test
method. A combined `feature-id/requirement-id` or
`feature-id|requirement-id` link MUST declare its feature owner. A link MAY
include a descriptive title after its requirement ID. The title MUST NOT
change feature or requirement identity. A separate legacy requirement MUST
match exactly one declared feature prefix. Missing, invalid, duplicate and
ambiguous metadata MUST be diagnosed when the analyzer is enabled.

The analyzer MUST report a migration diagnostic for safely pairable separate
feature and requirement metadata. Its code fix MUST preserve feature-only
ownership and emit one combined link for each requirement. The fixer MUST use
available feature-document titles without inventing missing titles.

When feature documents are supplied to the analyzer, it MUST diagnose
requirement IDs absent from active and planned feature documents. The analyzer
MUST report an invalid inventory rather than treating it as empty. A planned
declaration MUST NOT count as active or passing evidence. When no feature
inventory is available, the analyzer MUST NOT claim an ID is unknown.

**Acceptance:** analyzer and code-fix fixtures cover all four frameworks,
multiple features and requirements, legacy and combined forms, active and
planned documents, unknown IDs, invalid inventories, and Fix All.

**Security:** source metadata MUST NOT be interpreted as successful
execution, and suppression of a failing diagnostic is not a repair.

### FEAT-03-002 - Deterministic source-only index

The generator MUST read source without loading assemblies, emit a stable
versioned JSON index and fail on ambiguous source metadata. The index MUST
retain all declared features and explicit feature/requirement pairs and
distinguish static case descriptors from actual discovered or executed cases.
The project scanner MUST recognize supported unconditional MSTest package
references that supply its global using and fail rather than guess for
conditional or modified imports. Both consumer profiles MUST generate the
index in enabled CI or the local-only validation procedure without requiring
a committed copy. The required declaration gate MUST compare active
requirement IDs with the editable ledger and source links, requiring a
validated repository-local alternative or approved waiver when a requirement
has no C# source link. Known planned links remain source traceability only;
they MUST NOT satisfy the active declaration gate. Missing-only methods
cannot satisfy the gate.

**Acceptance:** focused tests cover native and convenience forms,
multi-feature links, parameterized/dynamic descriptors, duplicate identities,
invalid metadata, generated MSTest imports, deterministic output, bounded
source traversal, active versus planned requirement inventory, missing declarations, alternative
procedures and expired waivers. CI uploads the index and a PR
base/head declaration delta as source-only review artifacts. Diff tests cover
added, removed and changed declarations, unchanged indexes and invalid input.
Project-aware
parsing tests cover C# 15 union syntax, framework and project symbols,
language/define overrides and rejection of conditional or unresolved
settings.

**Security:** a source-only index MUST NOT fill metadata omitted by a TRX
runner or claim that an unobserved scenario passed.

### FEAT-03-003 - Metadata-bearing runner output

MSTest, xUnit v2/v3 and NUnit test runs MUST produce TRX containing
runner-provided Feature and Requirement metadata for native annotations
and convenience attributes where supported. Requirement metadata MUST
preserve the explicit feature/requirement pair as one runner value. Evidence
import MUST derive its feature and requirement IDs from that runner value
without consulting source. Separate feature metadata MAY repeat for a test
covering more than one feature. The MSTest,
NUnit and xUnit v3
adapter packages and the Governance TRX logger MUST provide `net10.0` and
`net11.0` assets; the xUnit v2 adapter remains `netstandard2.0`. Missing
metadata MUST fail TRX extraction, rather than being supplied from a source
index.

**Acceptance:** `verify-trx-metadata.sh` runs real fixtures under all four
frameworks on .NET 10 and .NET 11 and strictly imports their metadata;
xUnit v3 uses its VSTest adapter instead of the standalone in-process runner.
The packaged local-consumer check runs on both target frameworks.
`verify-trx-outcomes.sh` checks actual MSTest parameterized pass/fail,
skipped outcomes and distinct reruns without making the normal suite fail.

**Security:** the logger reads runner `TestCase.Traits` only and does not load
source to enrich results. Imports fail when neither Feature nor a valid
combined Requirement supplies an owner.

## Metrics Impact

**Instruments:** none - no runtime instruments are added.

No runtime instruments are added; the generator reports declared test
and feature counts only.

**Diagnostics:** `MGTEST006`, `MGTEST007`, `MGTEST008`

## Verification

`TestMetadataAnalyzerTests`, `TraceabilityGeneratorTests`, logger unit tests
and the real TRX metadata/outcome scripts exercise these rules.
`tests/verify-local-consumer.sh` exercises packaged metadata,
analyzer and logger assemblies, including a real compiler rejection of
missing metadata in an external project. Governance and package CI generate
a source-only index as a run artifact; Governance compares source declarations
between PR base and head. Both consumer profiles
require fresh source and active-requirement/ledger validation; protected hosted
execution proof remains separate.

## Diagrams

Source annotations feed the static index; independently, the runner emits
TRX for `evidence test import`. Neither output is substituted for the other.
