using System.Globalization;

namespace Mauve.Governance.Build;

/// <summary>
/// Represents a semantic version extracted from a changelog heading.
/// </summary>
/// <param name="Major">The major version, limited to a nonnegative 32-bit integer.</param>
/// <param name="Minor">The minor version, limited to a nonnegative 32-bit integer.</param>
/// <param name="Patch">The patch version, limited to a nonnegative 32-bit integer.</param>
/// <param name="Prerelease">The optional prerelease identifiers.</param>
/// <param name="BuildMetadata">The optional build metadata, ignored in equality and precedence.</param>
public readonly record struct VersionValue(int Major, int Minor, int Patch, string Prerelease = "", string BuildMetadata = "") : IComparable<VersionValue>
{
    /// <summary>
    /// Parses a semantic version value from a changelog heading.
    /// </summary>
    /// <param name="value">A version such as <c>1.2.3</c>, <c>1.2.3-beta.1</c>, or <c>1.2.3+sha</c>.</param>
    /// <param name="version">The parsed version.</param>
    /// <returns><see langword="true"/> when the version is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryParse(string? value, out VersionValue version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = value.Trim();
        if (normalized.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[1..];
        }

        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        var buildMetadata = string.Empty;
        var buildIndex = normalized.IndexOf('+');
        if (buildIndex >= 0)
        {
            buildMetadata = normalized[(buildIndex + 1)..];
            normalized = normalized[..buildIndex];
            if (!ValidIdentifiers(buildMetadata, false))
            {
                return false;
            }
        }

        var prerelease = string.Empty;
        var prereleaseIndex = normalized.IndexOf('-');
        if (prereleaseIndex >= 0)
        {
            prerelease = normalized[(prereleaseIndex + 1)..];
            normalized = normalized[..prereleaseIndex];
            if (!ValidIdentifiers(prerelease, true))
            {
                return false;
            }
        }

        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        var parts = normalized.Split('.', StringSplitOptions.None);
        if (parts.Length != 3 || parts.Any(part => !IsNumeric(part) || (part.Length > 1 && part[0] == '0')))
        {
            return false;
        }

        if (!int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major) ||
            !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var minor) ||
            !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var patch))
        {
            return false;
        }

        version = new VersionValue(major, minor, patch, prerelease, buildMetadata);
        return true;
    }

    /// <summary>
    /// Parses a semantic version value or throws when it is invalid.
    /// </summary>
    /// <param name="value">The version text, optionally prefixed by <c>v</c>.</param>
    /// <returns>The parsed version.</returns>
    /// <exception cref="InvalidOperationException">The version is invalid or its numeric components exceed 32-bit limits.</exception>
    public static VersionValue Parse(string value)
    {
        if (!TryParse(value, out var parsed))
        {
            throw new InvalidOperationException($"'{value}' is not a valid semantic version.");
        }

        return parsed;
    }

    /// <summary>
    /// Gets a value indicating whether this version includes a prerelease suffix.
    /// </summary>
    public bool IsPrerelease => !string.IsNullOrEmpty(Prerelease);

    /// <summary>Compares semantic precedence, ignoring build metadata.</summary>
    public int CompareTo(VersionValue other)
    {
        var major = Major.CompareTo(other.Major);
        if (major != 0) return major;

        var minor = Minor.CompareTo(other.Minor);
        if (minor != 0) return minor;

        var patch = Patch.CompareTo(other.Patch);
        if (patch != 0) return patch;

        return ComparePrerelease(Prerelease, other.Prerelease);
    }

    /// <summary>Compares version identity, ignoring build metadata.</summary>
    public bool Equals(VersionValue other) =>
        Major == other.Major &&
        Minor == other.Minor &&
        Patch == other.Patch &&
        string.Equals(Prerelease ?? string.Empty, other.Prerelease ?? string.Empty, StringComparison.Ordinal);

    /// <summary>Returns a hash consistent with version identity.</summary>
    public override int GetHashCode() =>
        HashCode.Combine(Major, Minor, Patch,
            StringComparer.Ordinal.GetHashCode(Prerelease ?? string.Empty));

    /// <summary>Formats the version including any build metadata.</summary>
    public override string ToString()
    {
        var version = string.IsNullOrEmpty(Prerelease)
            ? $"{Major}.{Minor}.{Patch}"
            : $"{Major}.{Minor}.{Patch}-{Prerelease}";

        return string.IsNullOrEmpty(BuildMetadata)
            ? version
            : $"{version}+{BuildMetadata}";
    }

    private static int ComparePrerelease(string left, string right)
    {
        if (string.IsNullOrEmpty(left) && string.IsNullOrEmpty(right))
        {
            return 0;
        }

        if (string.IsNullOrEmpty(left)) return 1;
        if (string.IsNullOrEmpty(right)) return -1;

        var leftParts = left.Split('.', StringSplitOptions.None);
        var rightParts = right.Split('.', StringSplitOptions.None);
        var length = Math.Min(leftParts.Length, rightParts.Length);

        for (var index = 0; index < length; index++)
        {
            var leftPart = leftParts[index];
            var rightPart = rightParts[index];

            if (leftPart == rightPart)
            {
                continue;
            }

            var leftNumeric = IsNumeric(leftPart);
            var rightNumeric = IsNumeric(rightPart);

            if (leftNumeric && rightNumeric)
            {
                var numericLength = leftPart.Length.CompareTo(rightPart.Length);
                if (numericLength != 0) return numericLength;
                return string.CompareOrdinal(leftPart, rightPart);
            }
            if (leftNumeric) return -1;
            if (rightNumeric) return 1;

            var comparison = string.CompareOrdinal(leftPart, rightPart);
            if (comparison != 0) return comparison;
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }

    private static bool IsNumeric(string value) =>
        value.Length > 0 && value.All(character => character is >= '0' and <= '9');

    private static bool ValidIdentifiers(string value, bool prerelease) =>
        value.Split('.').All(part =>
            part.Length > 0 &&
            part.All(character => character is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '-') &&
            (!prerelease || !IsNumeric(part) || part.Length == 1 || part[0] != '0'));
}
