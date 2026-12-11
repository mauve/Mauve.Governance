using System.Text.RegularExpressions;

namespace Mauve.Governance.Build;

public static partial class ChangelogReleaseNotes
{
    private static readonly Regex HeadingPattern = HeadingRegex();
    private static readonly Regex SectionPattern = SectionRegex();

    public static string ExtractReleaseNotes(string changelogPath, string packageVersion, int releaseCount = -1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(changelogPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(packageVersion);

        if (releaseCount < -1 || releaseCount == 0)
        {
            throw new InvalidOperationException("ReleaseCount must be -1 or a positive integer.");
        }

        var fullPath = Path.GetFullPath(changelogPath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("CHANGELOG.md was not found.", fullPath);
        }

        var text = File.ReadAllText(fullPath);
        var entries = ParseEntries(text);
        if (entries.Count == 0)
        {
            throw new InvalidOperationException($"No version headings were found in '{fullPath}'.");
        }

        var currentVersion = ParseVersion(packageVersion);
        var matching = entries
            .Where(entry => entry.Version.Equals(currentVersion))
            .OrderByDescending(entry => entry.Version)
            .ToList();

        if (matching.Count == 0)
        {
            throw new InvalidOperationException(
                $"The package version '{packageVersion}' does not match a changelog heading in '{fullPath}'.");
        }

        var currentSection = matching[0];
        if (string.IsNullOrWhiteSpace(currentSection.Body))
        {
            throw new InvalidOperationException(
                $"The changelog section for '{packageVersion}' is empty in '{fullPath}'.");
        }

        var available = entries
            .Where(entry => entry.Version.CompareTo(currentVersion) <= 0)
            .OrderByDescending(entry => entry.Version)
            .ToList();

        var selected = releaseCount < 0
            ? SelectSameMinorEntries(available, currentVersion)
            : SelectWindow(available, currentVersion, releaseCount);

        if (selected.Count == 0)
        {
            throw new InvalidOperationException(
                $"No release notes were available for '{packageVersion}' in '{fullPath}'.");
        }

        var selectedBodies = selected
            .Select(entry => entry.Body.Trim())
            .Where(body => !string.IsNullOrWhiteSpace(body))
            .ToList();

        if (selectedBodies.Count == 0)
        {
            throw new InvalidOperationException(
                $"No release notes were available for '{packageVersion}' in '{fullPath}'.");
        }

        return string.Join(Environment.NewLine + Environment.NewLine, selectedBodies)
            .Trim();
    }

    private static List<VersionEntry> ParseEntries(string text)
    {
        var entries = new List<VersionEntry>();
        foreach (Match match in HeadingPattern.Matches(text))
        {
            var versionText = match.Groups["version"].Value.Trim();
            if (!TryParseVersion(versionText, out var version))
            {
                continue;
            }

            var sectionStart = match.Index + match.Length;
            var nextHeading = SectionPattern.Match(text, sectionStart);
            var sectionEnd = nextHeading.Success ? nextHeading.Index : text.Length;
            var body = text.Substring(sectionStart, sectionEnd - sectionStart).Trim();
            entries.Add(new VersionEntry(version, versionText, body));
        }

        return entries;
    }

    private static List<VersionEntry> SelectSameMinorEntries(List<VersionEntry> entries, VersionValue version)
    {
        var sameMinor = entries
            .Where(entry => entry.Version.Major == version.Major &&
                entry.Version.Minor == version.Minor)
            .OrderByDescending(entry => entry.Version)
            .ToList();

        if (sameMinor.Count == 0)
        {
            return [];
        }

        return sameMinor;
    }

    private static List<VersionEntry> SelectWindow(List<VersionEntry> entries, VersionValue version, int releaseCount)
    {
        var versionsInWindow = entries
            .Where(entry => entry.Version.Major == version.Major &&
                entry.Version.Minor == version.Minor)
            .OrderByDescending(entry => entry.Version)
            .Take(releaseCount)
            .ToList();

        return versionsInWindow;
    }

    private static VersionValue ParseVersion(string packageVersion)
    {
        var versionText = packageVersion.Trim();
        if (versionText.StartsWith("v", StringComparison.OrdinalIgnoreCase))
        {
            versionText = versionText[1..];
        }

        if (!TryParseVersion(versionText, out var version))
        {
            throw new InvalidOperationException($"'{packageVersion}' is not a valid semantic version.");
        }

        return version;
    }

    private static bool TryParseVersion(string value, out VersionValue version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var prerelease = string.Empty;
        var separator = value.IndexOf('-');
        if (separator >= 0)
        {
            prerelease = value[(separator + 1)..];
            value = value[..separator];
            if (string.IsNullOrWhiteSpace(prerelease))
            {
                return false;
            }
        }

        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var parts = value.Split('.', StringSplitOptions.None);
        if (parts.Length != 3 || parts.Any(part => string.IsNullOrWhiteSpace(part)))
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

    private readonly record struct VersionValue(int Major, int Minor, int Patch, string Prerelease = "") : IComparable<VersionValue>
    {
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

    private readonly record struct VersionEntry(VersionValue Version, string VersionText, string Body);

    [GeneratedRegex(@"(?m)^## \[(?<version>[^\]]+)\] - (?<date>\d{4}-\d{2}-\d{2})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"(?m)^## ", RegexOptions.CultureInvariant)]
    private static partial Regex SectionRegex();
}
