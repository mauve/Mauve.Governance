# FEAT-07: Declarative command-line interface

## Status

**PARTIAL**. The Tool declares its command model through Mauve.Cli's
source-generated API and process tests cover the redesigned grammar. The
required Mauve.Cli 1.1.0 package is locally verified but is not yet available
from NuGet.org, so clean external restores remain blocked until that release.

## Capability

Provide a discoverable command tree for repository users and maintainers,
with typed positional operands and options bound before command handlers run.

## Context

The Tool targets `net10.0` and `net11.0`. Its CLI is an intentionally breaking
surface change: existing flat commands and option-based primary paths are not
aliases. The audience-based grouping and grammar are recorded in
[ADR-001](../Architecture/ADR-001-Declarative-Command-Tree.md).

## Requirements

### FEAT-07-001 - Typed audience-based command tree

The Tool MUST use Mauve.Cli's declarative source generator for command
definitions and invocation. Consumer operations MUST be grouped under
`repo` or `evidence`; maintainer-only release operations MUST be grouped
under `maintainer`. Primary operands MUST be positional, with options
reserved for modifiers, optional inputs and release metadata. The Tool MUST
not retain the former flat command names as aliases.

The command paths are:

- `version`, with an optional requirement for the Tool package version
- `repo init`, `repo update`, `repo validate`, `repo doctor`, `repo upgrade`
- `evidence source generate`, `evidence source diff`, `evidence test import`
- `maintainer release notes`, `maintainer release evidence`,
  `maintainer packages verify`

Syntax and validation failures MUST retain `MG-GOV-0001` and exit code 2.
Operation failures handled by the Tool MUST retain `MG-GOV-0002` and their
existing exit behavior. Successful `repo validate` output MUST report the
installed template version and active and planned feature requirement counts.
Planned work MUST be labeled so it cannot be mistaken for executed-test
evidence. The Tool MUST report its package version and reject invalid or
unsatisfied version requirements.

**Acceptance:** process tests verify the complete help tree, documented
arguments/options, repeated positional TRX input, update mode validation,
rejection of old flat names, stable diagnostic codes and exit codes, and the
grouped validation report with truthful planned-work labels. Version checks
cover accepted, rejected and malformed requirements.

**Security:** parsing and cross-validation MUST complete before side effects;
unexpected parser input MUST not be interpreted as a different operation.

## Metrics Impact

**Instruments:** none - command parsing adds no runtime telemetry.

## Verification

`Mauve.Governance.TestResults.Tests/CliProcessTests.cs` verifies command
help and process behavior. Tool build and test commands are recorded with
their actual target frameworks and package source in the validation ledger.

## Diagrams

The command tree in this feature and its ADR fully describes the CLI boundary;
a separate interaction diagram would repeat the same hierarchy.
