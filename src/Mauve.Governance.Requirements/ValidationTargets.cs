using Markdig;
using Markdig.Extensions.Tables;
using System.Text.RegularExpressions;

namespace Mauve.Governance.Requirements;

public sealed record ValidationTarget(string Id, string Description, string Prerequisites);

public static class ValidationTargets
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();
    private static readonly string[] Columns = ["Target", "Description", "Prerequisites"];

    public static bool IsValidId(string? value) =>
        value is { Length: > 0 and <= 128 } &&
        IsAsciiLetterOrDigit(value[0]) &&
        IsAsciiLetterOrDigit(value[value.Length - 1]) &&
        value.All(static c => IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');

    public static IReadOnlyList<ValidationTarget> Load(string root)
    {
        if (root is null) throw new ArgumentNullException(nameof(root));
        if (string.IsNullOrWhiteSpace(root)) throw new ArgumentException("The value must not be empty or whitespace.", nameof(root));
        var docs = Path.Combine(root, "docs");
        var path = Path.Combine(docs, "validation-targets.md");
        if (!Directory.Exists(root) || IsLink(root) || !Directory.Exists(docs) || IsLink(docs) ||
            !File.Exists(path) || IsLink(path))
        {
            throw new InvalidDataException("Validation targets catalog is missing or linked.");
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var source = RequirementDocuments.ReadBounded(stream);
        var targets = new List<ValidationTarget>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var count = 0;
        foreach (var table in Markdown.Parse(source, Pipeline).OfType<Table>())
        {
            var lines = source.AsSpan(table.Span.Start, table.Span.Length).ToString()
                .Split('\n').Select(static line => line.TrimEnd('\r')).ToArray();
            var heading = Cells(lines[0]);
            if (heading is not null && heading.Length > 0 && heading[0] == "Target" &&
                !heading.SequenceEqual(Columns))
            {
                throw new InvalidDataException("Validation targets catalog columns are malformed.");
            }
            if (heading is null || !heading.SequenceEqual(Columns))
            {
                continue;
            }

            count++;
            if (lines.Length < 2 || Cells(lines[1]) is not { Length: 3 } divider ||
                divider.Any(static cell => !Regex.IsMatch(cell, @"^:?-{3,}:?$")))
            {
                throw new InvalidDataException("Validation targets catalog separator is malformed.");
            }
            foreach (var line in lines.Skip(2).Where(static line => !string.IsNullOrWhiteSpace(line)))
            {
                var cells = Cells(line);
                if (cells is not { Length: 3 } || !IsValidId(cells[0]) ||
                    string.IsNullOrWhiteSpace(cells[1]) || !ids.Add(cells[0]))
                {
                    throw new InvalidDataException("Validation targets catalog has an invalid or duplicate row.");
                }
                targets.Add(new(cells[0], cells[1], cells[2]));
            }
        }

        if (count != 1 || !ids.Contains("portable"))
        {
            throw new InvalidDataException("Validation targets catalog must contain exactly one table and the portable target.");
        }
        return targets.AsReadOnly();
    }

    private static string[]? Cells(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed[0] != '|' || trimmed[trimmed.Length - 1] != '|')
        {
            return null;
        }

        var cells = new List<string>();
        var start = 1;
        var code = false;
        for (var index = 1; index < trimmed.Length; index++)
        {
            if (trimmed[index] == '`' && trimmed[index - 1] != '\\')
            {
                code = !code;
            }
            else if (trimmed[index] == '|' && !code && trimmed[index - 1] != '\\')
            {
                cells.Add(trimmed.Substring(start, index - start).Trim());
                start = index + 1;
            }
        }
        return code || start != trimmed.Length ? null : cells.ToArray();
    }

    private static bool IsLink(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static bool IsAsciiLetterOrDigit(char value) =>
        value is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9';
}
