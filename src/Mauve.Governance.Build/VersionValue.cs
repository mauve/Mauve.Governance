namespace Mauve.Governance.Build;

/// <summary>
/// Represents a semantic version extracted from a changelog heading.
/// </summary>
public readonly record struct VersionValue(int Major, int Minor, int Patch, string Prerelease = "") : IComparable<VersionValue>
{
    /// <summary>
    /// Parses a semantic version value from a changelog heading.
    /// </summary>
    /// <param name="value">A version such as <c>1.2.3</c> or <c>1.2.3-beta.1</c>.</param>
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
        if (normalized.StartsWith('v', StringComparison.OrdinalIgnoreCase))
        {
            normalized = normalized[1..];
        }

        if (string.IsNullOrWhiteSpace(normalized))
        {
            return false;
        }

        var prerelease = string.Empty;
        var separator = normalized.IndexOf('-');
        if (separator >= 0)
        {
            prerelease = normalized[(separator + 1)..];
            normalized = normalized[..separator];
            if (string.IsNullOrWhiteSpace(prerelease))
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

        version = new VersionValue(major, minor, patch, prerelease);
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

        if (string.IsNullOrEmpty(Prerelease) && string.IsNullOrEmpty(other.Prerelease)) return 0;
        if (string.IsNullOrEmpty(Prerelease)) return 1;
        if (string.IsNullOrEmpty(other.Prerelease)) return -1;

        return StringComparer.OrdinalIgnoreCase.Compare(Prerelease, other.Prerelease);
    }

    public override string ToString() =>
        string.IsNullOrEmpty(Prerelease) ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Prerelease}";
}
