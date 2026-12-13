using System;

namespace Mauve.Governance.Metadata;

internal static class RequirementMetadata
{
    internal static bool HasOwner(string value)
    {
        var space = value.IndexOf(' ');
        var identifier = space < 0 ? value : value.Substring(0, space);
        return identifier.IndexOf('|') >= 0 || identifier.IndexOf('/') >= 0;
    }

    internal static bool TryParse(string value, out string feature, out string requirement)
    {
        feature = "";
        requirement = "";
        var space = value.IndexOf(' ');
        var identifier = space < 0 ? value : value.Substring(0, space);
        var pipe = identifier.IndexOf('|');
        var slash = identifier.IndexOf('/');
        if ((pipe >= 0) == (slash >= 0))
        {
            return false;
        }

        var separator = pipe >= 0 ? pipe : slash;
        feature = value.Substring(0, separator);
        requirement = identifier.Substring(separator + 1);
        if (space >= 0 && (space == value.Length - 1 || string.IsNullOrWhiteSpace(value.Substring(space + 1))))
        {
            return false;
        }

        return IsIdentifier(feature, "FEAT-") && IsIdentifier(requirement, "");
    }

    internal static bool IsIdentifier(string value, string prefix)
    {
        if (!value.StartsWith(prefix, StringComparison.Ordinal) || value.Length <= prefix.Length ||
            !IsAlphanumeric(value[prefix.Length]) || !IsAlphanumeric(value[value.Length - 1]))
        {
            return false;
        }

        for (var index = prefix.Length; index < value.Length; index++)
        {
            var c = value[index];
            if (!IsAlphanumeric(c) && c != '-' && c != '_' && c != '.')
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAlphanumeric(char c) =>
        c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9';
}
