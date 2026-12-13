using System;
using System.Linq;
using Markdig;
using Markdig.Syntax;

namespace Mauve.Governance.Requirements;

internal static class RequirementDocument
{
    internal static Block[] Parse(string source) => Markdown.Parse(source).ToArray();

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

    internal static bool IsValidIdentifier(string value, string prefix, int maxSuffixLength)
    {
        var start = prefix.Length;
        if (!value.StartsWith(prefix, StringComparison.Ordinal) ||
            value.Length <= start || value.Length - start > maxSuffixLength ||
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
