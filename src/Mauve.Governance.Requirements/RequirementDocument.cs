using Markdig.Syntax;

namespace Mauve.Governance.Requirements;

/// <summary>A parsed feature document, without repository or policy validation.</summary>
public sealed class RequirementDocument
{
    private RequirementDocument(ParsedDocument parsed)
    {
        Parsed = parsed;
        var sections = new List<RequirementDocumentSection>();
        var requirements = new List<RequirementDocumentRequirement>();
        for (var index = 0; index < parsed.Blocks.Length; index++)
        {
            if (parsed.Blocks[index] is HeadingBlock { Level: 2 } heading)
            {
                sections.Add(new RequirementDocumentSection(
                    RequirementDocumentSyntax.HeadingText(parsed.Source, heading),
                    Content(parsed, index, 2), heading.Line + 1));
            }
        }

        foreach (var declaration in parsed.Requirements)
        {
            var heading = (HeadingBlock)parsed.Blocks[declaration.BlockIndex];
            var statements = StatementLines(parsed, declaration.BlockIndex);
            requirements.Add(new RequirementDocumentRequirement(
                declaration.Id, declaration.Title, Content(parsed, declaration.BlockIndex, 3), heading.Line + 1)
            {
                SecurityStatements = statements.Where(line => line.StartsWith("**Security:**", StringComparison.Ordinal))
                    .ToList().AsReadOnly(),
                AcceptanceStatements = statements.Where(line => line.StartsWith("**Acceptance:**", StringComparison.Ordinal))
                    .ToList().AsReadOnly()
            });
        }

        Sections = sections.AsReadOnly();
        Requirements = requirements.AsReadOnly();
        Metrics = RequirementDocuments.ReadMetricValues(parsed.Source, parsed.Blocks).AsReadOnly();
    }

    internal ParsedDocument Parsed { get; }

    /// <summary>The owning feature identifier.</summary>
    public string FeatureId => Parsed.FeatureId;

    /// <summary>The feature heading title, or an empty string when absent.</summary>
    public string Title => Parsed.Title;

    /// <summary>Top-level sections in document order, including repeated headings.</summary>
    public IReadOnlyList<RequirementDocumentSection> Sections { get; }

    /// <summary>Requirement declarations in document order.</summary>
    public IReadOnlyList<RequirementDocumentRequirement> Requirements { get; }

    /// <summary>Labeled values from the first Metrics Impact section, excluding code and HTML blocks.</summary>
    public IReadOnlyList<RequirementDocumentMetric> Metrics { get; }

    /// <summary>
    /// Parses UTF-8 from the stream's current position, leaving the stream open. Input must be
    /// at most 1 MiB, including any UTF-8 BOM. The stream need not support seeking.
    /// </summary>
    /// <exception cref="ArgumentNullException">The stream is null.</exception>
    /// <exception cref="InvalidDataException">The input is too large, invalid UTF-8, or has invalid feature or requirement identifiers.</exception>
    /// <remarks>
    /// Parsing checks document identity and requirement identifiers, not lifecycle sections,
    /// acceptance or security statements, filenames, or repository-wide uniqueness.
    /// The parser can read one additional byte to detect oversized input. Stream read errors
    /// propagate to the caller.
    /// </remarks>
    public static RequirementDocument Parse(Stream stream)
    {
        if (stream is null) throw new ArgumentNullException(nameof(stream));
        return new RequirementDocument(RequirementDocumentSyntax.Read(RequirementDocuments.ReadBounded(stream)));
    }

    private static string Content(ParsedDocument parsed, int index, int maximumHeadingLevel)
    {
        var heading = (HeadingBlock)parsed.Blocks[index];
        var start = Math.Min(heading.Span.End + 1, parsed.Source.Length);
        if (start < parsed.Source.Length && parsed.Source[start] == '\r')
        {
            start++;
        }
        if (start < parsed.Source.Length && parsed.Source[start] == '\n')
        {
            start++;
        }

        var end = parsed.Source.Length;
        for (var next = index + 1; next < parsed.Blocks.Length; next++)
        {
            if (parsed.Blocks[next] is HeadingBlock nextHeading && nextHeading.Level <= maximumHeadingLevel)
            {
                end = nextHeading.Span.Start;
                break;
            }
        }
        return parsed.Source.Substring(start, end - start);
    }

    private static List<string> StatementLines(ParsedDocument parsed, int index)
    {
        var lines = new List<string>();
        for (var next = index + 1; next < parsed.Blocks.Length; next++)
        {
            if (parsed.Blocks[next] is HeadingBlock { Level: <= 3 })
            {
                break;
            }
            if (parsed.Blocks[next] is ParagraphBlock paragraph)
            {
                lines.AddRange(RequirementDocuments.ParagraphLines(parsed.Source, paragraph));
            }
        }
        return lines;
    }
}

/// <summary>A level-two section and its original Markdown content.</summary>
/// <param name="Heading">The section heading text.</param>
/// <param name="Content">The Markdown after the heading and before the next level-one or level-two heading.</param>
/// <param name="Line">The one-based source line of the heading.</param>
public sealed record RequirementDocumentSection(string Heading, string Content, int Line);

/// <summary>A level-three requirement heading and its original Markdown content.</summary>
/// <param name="Id">The requirement identifier.</param>
/// <param name="Title">The heading title, or an empty string when absent.</param>
/// <param name="Content">The Markdown after the heading and before the next heading of level three or less.</param>
/// <param name="Line">The one-based source line of the heading.</param>
public sealed record RequirementDocumentRequirement(string Id, string Title, string Content, int Line)
{
    /// <summary>Security statement lines outside code and HTML blocks, including the label.</summary>
    public IReadOnlyList<string> SecurityStatements { get; init; } = Array.Empty<string>();

    /// <summary>Acceptance statement lines outside code and HTML blocks, including the label.</summary>
    public IReadOnlyList<string> AcceptanceStatements { get; init; } = Array.Empty<string>();
}

/// <summary>A labeled Metrics Impact value, including multiline Markdown.</summary>
/// <param name="Label">The metric field label without Markdown markers.</param>
/// <param name="Value">The field value, excluding code and HTML blocks.</param>
/// <param name="Line">The one-based source line of the label.</param>
public sealed record RequirementDocumentMetric(string Label, string Value, int Line);
