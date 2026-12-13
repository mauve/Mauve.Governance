using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Markdig;
using Markdig.Syntax;

namespace Mauve.Governance.Requirements;

internal static class RequirementDocumentSyntax
{
    internal static Block[] Parse(string source) => Markdown.Parse(source).ToArray();

    internal static ParsedDocument Read(string source)
    {
        var firstLineEnd = source.IndexOf('\n');
        var firstLine = source.Substring(0, firstLineEnd < 0 ? source.Length : firstLineEnd).TrimEnd('\r');
        if (!TryGetFeatureId(firstLine, out var feature) || !IsValidIdentifier(feature, "FEAT-"))
        {
            throw new InvalidDataException("Feature document must begin with a valid owning FEAT heading.");
        }

        var blocks = Parse(source);
        if (!HasLeadingFeatureHeading(blocks))
        {
            throw new InvalidDataException("Feature document must begin with an owning FEAT heading.");
        }

        var title = firstLine.Substring(2 + feature.Length).Trim().TrimStart(':').Trim();
        var declarations = new List<RequirementDeclaration>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < blocks.Length; index++)
        {
            if (blocks[index] is not HeadingBlock { Level: 3 } heading ||
                !TryGetRequirement(HeadingText(source, heading), out var id, out var requirementTitle))
            {
                continue;
            }

            if (!IsValidIdentifier(id, feature + "-") || !ids.Add(id))
            {
                throw new InvalidDataException("Duplicate, malformed or cross-feature requirement ID.");
            }

            declarations.Add(new RequirementDeclaration(id, requirementTitle, index));
        }

        return new ParsedDocument(source, feature, title, blocks, declarations);
    }

    internal static bool HasLeadingFeatureHeading(Block[] blocks) =>
        blocks.Length != 0 && blocks[0] is HeadingBlock { Level: 1 } heading && heading.Span.Start == 0;

    internal static bool TryGetFeatureId(string firstLine, out string feature)
    {
        feature = "";
        if (!firstLine.StartsWith("# FEAT-", StringComparison.Ordinal))
        {
            return false;
        }

        feature = firstLine.Substring(2).Split(new[] { ':', ' ' }, 2)[0];
        return true;
    }

    internal static bool IsValidIdentifier(string value, string prefix)
    {
        var start = prefix.Length;
        if (!value.StartsWith(prefix, StringComparison.Ordinal) ||
            value.Length <= start || value.Length - start > 128 ||
            !IsAlphanumeric(value[start]) || !IsAlphanumeric(value[value.Length - 1]))
        {
            return false;
        }

        for (var index = start; index < value.Length; index++)
        {
            var character = value[index];
            if (!IsAlphanumeric(character) && character != '-' && character != '_' && character != '.')
            {
                return false;
            }
        }

        return true;
    }

    internal static string HeadingText(string source, HeadingBlock heading)
    {
        var start = heading.Span.Start;
        var end = source.IndexOf('\n', start);
        var line = source.Substring(start, (end < 0 ? source.Length : end) - start).TrimEnd('\r');
        return HeadingLineText(line, heading.Level);
    }

    internal static string HeadingLineText(string line, int level)
    {
        if (line.StartsWith(new string('#', level) + " ", StringComparison.Ordinal))
        {
            return line.Substring(level + 1).Trim();
        }

        return line.Trim();
    }

    internal static bool TryGetRequirement(string headingText, out string id, out string title)
    {
        id = "";
        title = "";
        if (!headingText.StartsWith("FEAT-", StringComparison.Ordinal))
        {
            return false;
        }

        id = headingText.Split(' ')[0];
        title = headingText.Substring(id.Length).Trim().TrimStart('-').Trim();
        return true;
    }

    private static bool IsAlphanumeric(char character) =>
        character >= 'A' && character <= 'Z' || character >= 'a' && character <= 'z' ||
        character >= '0' && character <= '9';
}

internal sealed class ParsedDocument(
    string source, string featureId, string title, Block[] blocks, List<RequirementDeclaration> requirements)
{
    internal string Source { get; } = source;
    internal string FeatureId { get; } = featureId;
    internal string Title { get; } = title;
    internal Block[] Blocks { get; } = blocks;
    internal List<RequirementDeclaration> Requirements { get; } = requirements;
}

internal sealed class RequirementDeclaration(string id, string title, int blockIndex)
{
    internal string Id { get; } = id;
    internal string Title { get; } = title;
    internal int BlockIndex { get; } = blockIndex;
}
