using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Mauve.Cli.Declarations;

namespace Mauve.Governance.Tool;

[CliCommand("notes", Description = "Validate a release tag and extract its changelog section.")]
internal sealed partial class ReleaseNotesCommand
{
    private static readonly Regex TagPattern = new(
        @"\Av(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex HeadingPattern = new(
        @"(?m)^## \[(?<version>[^\]]+)\] - (?<date>\d{4}-\d{2}-\d{2})\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex SectionPattern = new(
        @"(?m)^## ",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    [CliArgument("root", Description = "Repository containing the annotated release tag and changelog.")]
    public string Root { get; init; } = "";

    [CliArgument("tag", Description = "Annotated SemVer release tag, for example v0.16.0.")]
    public string Tag { get; init; } = "";

    [CliOption("changelog", Description = "Path to the Keep a Changelog document (default: CHANGELOG.md).")]
    public string? Changelog { get; init; }

    [CliOption("output", Description = "Path to write the selected release notes.")]
    public string? Output { get; init; }

    [CliHandler]
    internal int ExecuteCommand() => CommandErrors.Execute(() => Run(Root, Tag, Changelog, Output));

    private static int Run(string root, string tag, string? changelogPath, string? outputPath)
    {
        var repository = Path.GetFullPath(root);
        if (!Directory.Exists(repository))
        {
            throw new DirectoryNotFoundException(repository);
        }

        var match = TagPattern.Match(tag);
        if (!match.Success)
        {
            throw new InvalidDataException("Release tag must be vMAJOR.MINOR.PATCH with an optional SemVer prerelease.");
        }
        var prerelease = match.Groups[4].Value;
        if (prerelease.Split('.', StringSplitOptions.RemoveEmptyEntries).Any(
                component => component.All(char.IsAsciiDigit) &&
                             component.Length > 1 && component[0] == '0'))
        {
            throw new InvalidDataException("Numeric prerelease identifiers cannot have leading zeroes.");
        }

        var objectType = Git(repository, "cat-file", "-t", $"refs/tags/{tag}").Trim();
        if (!string.Equals(objectType, "tag", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Release tag must exist and be annotated.");
        }
        var taggedCommit = Git(repository, "rev-parse", $"refs/tags/{tag}^{{commit}}").Trim();
        var checkedOutCommit = Git(repository, "rev-parse", "HEAD").Trim();
        if (!string.Equals(taggedCommit, checkedOutCommit, StringComparison.Ordinal))
        {
            throw new InvalidDataException("The release tag must identify the checked-out commit.");
        }

        var version = tag[1..];
        var changelog = Path.GetFullPath(Path.Combine(repository, changelogPath ?? "CHANGELOG.md"));
        var text = File.ReadAllText(changelog);
        var headings = HeadingPattern.Matches(text).Where(item =>
            string.Equals(item.Groups["version"].Value, version, StringComparison.Ordinal)).ToArray();
        if (headings.Length != 1)
        {
            throw new InvalidDataException("CHANGELOG must contain exactly one dated heading for the release.");
        }
        if (!DateOnly.TryParseExact(headings[0].Groups["date"].Value, "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        {
            throw new InvalidDataException("The changelog release date is invalid.");
        }

        var sectionStart = headings[0].Index + headings[0].Length;
        var nextHeading = SectionPattern.Match(text, sectionStart);
        var sectionEnd = nextHeading.Success ? nextHeading.Index : text.Length;
        var notes = text[sectionStart..sectionEnd];
        notes = ReleaseReferencePattern().Replace(notes, string.Empty).Trim();
        if (notes.Length == 0)
        {
            throw new InvalidDataException("The release changelog section is empty.");
        }
        if (outputPath != null)
        {
            var destination = Path.GetFullPath(Path.Combine(repository, outputPath));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            RepositoryFiles.WriteAtomic(destination, notes + "\n");
        }
        Console.WriteLine(version);
        if (outputPath == null)
        {
            Console.Write(notes + "\n");
        }
        return 0;
    }

    private static string Git(string repository, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = repository,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        using var process = Process.Start(startInfo)
            ?? throw new IOException("Unable to start git.");
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidDataException($"git {string.Join(' ', arguments)} failed: {error.Trim()}");
        }
        return output;
    }

    [GeneratedRegex(@"(?m)^\[[^\]]+\]: .*$", RegexOptions.CultureInvariant)]
    private static partial Regex ReleaseReferencePattern();
}
