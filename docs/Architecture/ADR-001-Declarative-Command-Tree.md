# ADR-001: Declarative audience-based command tree

## Status

Accepted

## Context

The Tool's previous command surface was a flat list of operations using
`System.CommandLine`. Consumer repository tasks, test evidence, and release
maintenance had no visible grouping. Most primary values were named options,
and the command factories duplicated parser definitions and handler wiring.

The Tool must continue to target both .NET 10 and .NET 11. Mauve.Cli's
declarative generator is the supported parser implementation, provided its
runtime package supplies both target frameworks.

## Decision

Use Mauve.Cli's source-generated declarations and group the commands by
audience and purpose:

```text
governance
├── version [--require <comparisons>]
├── repo
│   ├── init <root>
│   ├── update <root>
│   ├── validate <root>
│   ├── doctor <root>
│   └── upgrade <root>
├── evidence
│   ├── source generate <root> <output>
│   ├── source diff <base> <head>
│   └── test import <trx>... --output <report>
└── maintainer
    ├── release
    │   ├── notes <root> <tag>
    │   └── evidence <directory> --cache ... --manifest ... --version ...
    └── packages verify <directory> <version> <manifest>
```

Primary operands are positional. Flags and options express modifiers,
optional files, repeated symbols, and distinct release metadata. Shared C#
parse options are composed through Mauve.Cli's typed option-pack mechanism.
No legacy command aliases or compatibility parser are retained.

## Consequences

Help presents related operations together, while typed declarations keep
parsing, requiredness, validation and help descriptions in one source.
Scripts and users of the prior flat grammar must migrate to the new paths.
Mauve.Cli must be released with both `net10.0` and `net11.0` runtime assets
before the Governance Tool dependency can be restored by external consumers.
The stable `MG-GOV-0001` and `MG-GOV-0002` error contracts remain in place.

## Links

- [FEAT-07: Declarative command-line interface](../Requirements/FEAT-07-Declarative-Command-Line.md)
