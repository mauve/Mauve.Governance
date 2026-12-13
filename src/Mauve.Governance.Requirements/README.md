# Mauve.Governance.Requirements

This library validates the structure and identifiers in Mauve.Governance
feature documents. Use it when building a tool that needs the same bounded
document checks as the Governance Tool.

The library does not decide whether a feature is true, whether its tests
passed, or whether the complete Governance policy is enforced. Those checks
require implementation and a required gate in the repository.

This package targets .NET 10 and .NET Standard 2.0. On .NET Standard 2.0,
validation waiver dates use `DateTime` (only the date is considered), and
target sets use `ISet<string>`; on .NET 10 these use `DateOnly` and
`IReadOnlySet<string>`, respectively. The .NET Standard validators use
time-limited regular expressions and may throw `RegexMatchTimeoutException`
when matching exceeds the limit. For the standard repository workflow, use
`Mauve.Governance.Tool` and see the
[profile guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/profiles.md).

## Parsing one feature document

```csharp
using Mauve.Governance.Requirements;

using var stream = File.OpenRead("feature.md");
var document = RequirementDocument.Parse(stream);
Console.WriteLine($"{document.FeatureId}: {document.Title}");
foreach (var requirement in document.Requirements)
{
    Console.WriteLine($"{requirement.Id}: {requirement.Title}");
}
```

`Parse` reads UTF-8 from the current stream position and leaves the stream
open, including on failure. Non-seekable streams are supported. The input is
limited to 1 MiB, including any UTF-8 BOM; invalid UTF-8, invalid feature or
requirement IDs, and duplicate requirement IDs throw `InvalidDataException`.
Stream I/O errors propagate. `Sections` and `Requirements` retain document
order, one-based heading lines, and the original Markdown content beneath each
heading. Requirement entries also expose security and acceptance statement
lines; `Metrics` exposes labeled values from the first Metrics Impact section.
Titles are empty strings when absent. Text in fenced code and HTML blocks
does not create headings or evidence statements.

Parsing checks one document's identity and requirement IDs. It does not check
filenames, lifecycle status, required sections, acceptance or security
statements, or uniqueness across documents. Use `RequirementDocuments.Validate`
for repository-level lifecycle and structural validation.
