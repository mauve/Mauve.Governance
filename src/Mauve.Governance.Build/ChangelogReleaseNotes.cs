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

        var fullPath = Path.GetFullPath(changelogPath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("CHANGELOG.md was not found.", fullPath);
        }

        using var stream = File.OpenRead(fullPath);
        return ExtractReleaseNotes(stream, packageVersion, releaseCount);
    }

    public static string ExtractReleaseNotes(Stream changelogStream, string packageVersion, int releaseCount = -1)
    {
        ArgumentNullException.ThrowIfNull(changelogStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(packageVersion);

        if (releaseCount < -1 || releaseCount == 0)
        {
            throw new InvalidOperationException("ReleaseCount must be -1 or a positive integer.");
        }

        var entries = ParseEntries(changelogStream);
        if (entries.Count == 0)
        {
            throw new InvalidOperationException("No version headings were found in the changelog.");
        }

        var currentVersion = VersionValue.Parse(packageVersion);
        var matching = entries
            .Where(entry => entry.Version.Equals(currentVersion))
            .OrderByDescending(entry => entry.Version)
            .ToList();

        if (matching.Count > 1)
        {
            throw new InvalidOperationException(
                $"Multiple changelog headings match the package version '{packageVersion}'.");
        }

        if (matching.Count == 0)
        {
            throw new InvalidOperationException(
                $"The package version '{packageVersion}' does not match a changelog heading.");
        }

        var currentSection = matching[0];
        if (string.IsNullOrWhiteSpace(currentSection.Body))
        {
            throw new InvalidOperationException(
                $"The changelog section for '{packageVersion}' is empty.");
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
                $"No release notes were available for '{packageVersion}'.");
        }

        var selectedBodies = selected
            .Select(entry => entry.Body.Trim())
            .Where(body => !string.IsNullOrWhiteSpace(body))
            .ToList();

        if (selectedBodies.Count == 0)
        {
            throw new InvalidOperationException(
                $"No release notes were available for '{packageVersion}'.");
        }

        return string.Join(Environment.NewLine + Environment.NewLine, selectedBodies)
            .Trim();
    }

    private static List<VersionEntry> ParseEntries(Stream changelogStream)
    {
        using var reader = new StreamReader(changelogStream, leaveOpen: true);
        var text = reader.ReadToEnd();

        var entries = new List<VersionEntry>();
        foreach (Match match in HeadingPattern.Matches(text))
        {
            var versionText = match.Groups["version"].Value.Trim();
            if (!VersionValue.TryParse(versionText, out var version))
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
        var candidateEntries = entries
            .Where(entry => entry.Version.CompareTo(version) <= 0)
            .OrderByDescending(entry => entry.Version)
            .ToList();

        var versionsInWindow = candidateEntries
            .Where(entry => entry.Version.Major == version.Major &&
                entry.Version.Minor == version.Minor)
            .OrderByDescending(entry => entry.Version)
            .Take(releaseCount)
            .ToList();

        return versionsInWindow;
    }

    private readonly record struct VersionEntry(VersionValue Version, string VersionText, string Body);

    [GeneratedRegex(@"(?m)^## \[(?<version>[^\]]+)\] - (?<date>\d{4}-\d{2}-\d{2})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"(?m)^## ", RegexOptions.CultureInvariant)]
    private static partial Regex SectionRegex();
}
