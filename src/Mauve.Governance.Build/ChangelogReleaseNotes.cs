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

        if (releaseCount == 0)
        {
            throw new InvalidOperationException("ReleaseCount must be positive or -1 to use the default same-minor window.");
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
            .Where(entry => entry.Version == currentVersion)
            .OrderByDescending(entry => entry.Version)
            .ToList();

        if (matching.Count == 0)
        {
            throw new InvalidOperationException(
                $"The package version '{packageVersion}' does not match a changelog heading in '{fullPath}'.");
        }

        var selected = releaseCount < 0
            ? SelectSameMinorEntries(entries, currentVersion)
            : SelectWindow(entries, currentVersion, releaseCount);

        if (selected.Count == 0)
        {
            throw new InvalidOperationException(
                $"No release notes were available for '{packageVersion}' in '{fullPath}'.");
        }

        return string.Join(Environment.NewLine + Environment.NewLine,
            selected.Select(entry => entry.Body.Trim()))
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
            .Where(entry => entry.Version.Major == version.Major && entry.Version.Minor == version.Minor)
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
            .Where(entry => entry.Version.Major == version.Major && entry.Version.Minor == version.Minor)
            .OrderByDescending(entry => entry.Version)
            .Take(releaseCount)
            .ToList();

        return versionsInWindow;
    }

    private static VersionValue ParseVersion(string packageVersion)
    {
        var versionText = packageVersion.Trim();
        if (versionText.StartsWith('v', StringComparison.OrdinalIgnoreCase))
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

        var index = value.IndexOf('-');
        if (index >= 0)
        {
            value = value[..index];
        }

        var parts = value.Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3)
        {
            return false;
        }

        if (!int.TryParse(parts[0], out var major) ||
            !int.TryParse(parts[1], out var minor) ||
            !int.TryParse(parts[2], out var patch))
        {
            return false;
        }

        version = new VersionValue(major, minor, patch);
        return true;
    }

    private readonly record struct VersionValue(int Major, int Minor, int Patch) : IComparable<VersionValue>
    {
        public int CompareTo(VersionValue other)
        {
            var major = Major.CompareTo(other.Major);
            if (major != 0) return major;

            var minor = Minor.CompareTo(other.Minor);
            if (minor != 0) return minor;

            return Patch.CompareTo(other.Patch);
        }

        public override string ToString() => $"{Major}.{Minor}.{Patch}";
    }

    private readonly record struct VersionEntry(VersionValue Version, string VersionText, string Body);

    [GeneratedRegex(@"(?m)^## \[(?<version>[^\]]+)\] - (?<date>\d{4}-\d{2}-\d{2})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"(?m)^## ", RegexOptions.CultureInvariant)]
    private static partial Regex SectionRegex();
}
