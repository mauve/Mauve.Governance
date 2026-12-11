namespace Mauve.Governance.Build;

/// <summary>
/// Represents a semantic version extracted from a changelog heading.
/// </summary>
public readonly record struct VersionValue(int Major, int Minor, int Patch, string Prerelease = "", string BuildMetadata = "") : IComparable<VersionValue>
{
    /// <summary>
    /// Parses a semantic version value from a changelog heading.
    /// </summary>
    /// <param name="value">A version such as <c>1.2.3</c>, <c>1.2.3-beta.1</c>, or <c>1.2.3+sha</c>.</param>
    /// <param name="version">The parsed version.</param>
    /// <returns><see langword="true"/> when the version is valid; otherwise <see langword="false"/>.</returns>
    public static bool TryParse(string value, out VersionValue version)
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
            if (string.IsNullOrWhiteSpace(buildMetadata) || buildMetadata.Split('.', StringSplitOptions.None).Any(string.IsNullOrWhiteSpace))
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
            if (string.IsNullOrWhiteSpace(prerelease) || prerelease.Split('.', StringSplitOptions.None).Any(string.IsNullOrWhiteSpace))
            {
                return false;
            }
        }

        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        var parts = normalized.Split('.', StringSplitOptions.None);
        if (parts.Length != 3 || parts.Any(string.IsNullOrWhiteSpace))
        {
            return false;
        }

        if (!int.TryParse(parts[0], out var major) ||
            !int.TryParse(parts[1], out var minor) ||
            !int.TryParse(parts[2], out var patch))
        {
            return false;
        }

        version = new VersionValue(major, minor, patch, prerelease, buildMetadata);
        return true;
    }

    /// <summary>
    /// Parses a semantic version value or throws when it is invalid.
    /// </summary>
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

    public bool Equals(VersionValue other) =>
        Major == other.Major &&
        Minor == other.Minor &&
        Patch == other.Patch &&
        string.Equals(Prerelease, other.Prerelease, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(BuildMetadata, other.BuildMetadata, StringComparison.OrdinalIgnoreCase);

    public override int GetHashCode() =>
        HashCode.Combine(Major, Minor, Patch,
            StringComparer.OrdinalIgnoreCase.GetHashCode(Prerelease ?? string.Empty),
            StringComparer.OrdinalIgnoreCase.GetHashCode(BuildMetadata ?? string.Empty));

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
        var length = Math.Max(leftParts.Length, rightParts.Length);

        for (var index = 0; index < length; index++)
        {
            var leftPart = index < leftParts.Length ? leftParts[index] : string.Empty;
            var rightPart = index < rightParts.Length ? rightParts[index] : string.Empty;

            if (leftPart == rightPart)
            {
                continue;
            }

            var leftNumeric = int.TryParse(leftPart, out var leftNumber);
            var rightNumeric = int.TryParse(rightPart, out var rightNumber);

            if (leftNumeric && rightNumeric) return leftNumber.CompareTo(rightNumber);
            if (leftNumeric) return -1;
            if (rightNumeric) return 1;

            var comparison = StringComparer.OrdinalIgnoreCase.Compare(leftPart, rightPart);
            if (comparison != 0) return comparison;
        }

        return leftParts.Length.CompareTo(rightParts.Length);
    }
}
