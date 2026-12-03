using System.CommandLine;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Mauve.Governance.Tool;

internal static class VerifyPackagesCommand
{
    private const int MaximumManifestBytes = 1024 * 1024;
    private const int MaximumPackages = 128;
    private const int MaximumEntries = 8192;
    private const long MaximumPackageBytes = 512L * 1024 * 1024;
    private const long MaximumEntryBytes = 128L * 1024 * 1024;
    private static readonly Regex PackageVersionPattern = new(
        @"\A(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(?:-([0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?\z",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private sealed class PackageManifest
    {
        public int SchemaVersion { get; set; }
        public PackageRule[]? Packages { get; set; }
    }

    private sealed class PackageRule
    {
        public string? Id { get; set; }
        public bool RequireSymbols { get; set; }
        public bool RequireRepositoryCommit { get; set; }
        public string? RepositoryUrl { get; set; }
        public string? LicenseExpression { get; set; }
        public bool RequireLicenseFile { get; set; } = true;
        public string[]? RequiredFiles { get; set; }
        public string[]? ForbiddenFiles { get; set; }
        public PackageDependency[]? Dependencies { get; set; }
    }

    private sealed class PackageDependency
    {
        public string? Id { get; set; }
        public string? Version { get; set; }
    }

    public static Command Create()
    {
        var directory = new Option<string>("--directory")
        {
            Description = "Directory containing the packages to inspect.",
            Required = true
        };
        var version = new Option<string>("--version")
        {
            Description = "Exact expected NuGet package version.",
            Required = true
        };
        var manifest = new Option<string>("--manifest")
        {
            Description = "Versioned JSON rules manifest describing the complete package set.",
            Required = true
        };
        var command = new Command("verify-packages", "Validate package sets and contents against a JSON manifest.");
        command.Options.Add(directory);
        command.Options.Add(version);
        command.Options.Add(manifest);
        command.SetAction(parse =>
        {
            var packageDirectory = parse.GetValue(directory);
            var packageVersion = parse.GetValue(version);
            var manifestPath = parse.GetValue(manifest);
            if (string.IsNullOrWhiteSpace(packageDirectory) ||
                string.IsNullOrWhiteSpace(packageVersion) ||
                string.IsNullOrWhiteSpace(manifestPath))
            {
                return CommandErrors.Usage("Specify --directory, --version and --manifest.");
            }
            return CommandErrors.Execute(() => Run(packageDirectory, packageVersion, manifestPath));
        });
        return command;
    }

    private static int Run(string directory, string version, string manifestPath)
    {
        var versionMatch = PackageVersionPattern.Match(version);
        if (!versionMatch.Success || versionMatch.Groups[4].Value.Split('.',
                StringSplitOptions.RemoveEmptyEntries).Any(component =>
                component.All(char.IsAsciiDigit) && component.Length > 1 && component[0] == '0'))
        {
            throw new InvalidDataException("Package version must be a SemVer version without build metadata.");
        }

        var packageDirectory = Path.GetFullPath(directory);
        var manifestFile = Path.GetFullPath(manifestPath);
        if (!Directory.Exists(packageDirectory))
        {
            throw new DirectoryNotFoundException(packageDirectory);
        }
        if (new FileInfo(manifestFile).Length > MaximumManifestBytes)
        {
            throw new InvalidDataException($"Package manifest exceeds {MaximumManifestBytes} bytes.");
        }
        var manifest = JsonSerializer.Deserialize<PackageManifest>(File.ReadAllBytes(manifestFile),
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            })
            ?? throw new InvalidDataException("Package manifest is empty.");
        if (manifest.SchemaVersion != 1 || manifest.Packages is not { Length: > 0 and <= MaximumPackages })
        {
            throw new InvalidDataException("Unsupported or invalid package manifest.");
        }
        if (manifest.Packages.Any(rule => string.IsNullOrWhiteSpace(rule.Id)) ||
            manifest.Packages.Select(rule => rule.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != manifest.Packages.Length)
        {
            throw new InvalidDataException("Package manifest IDs must be nonempty and unique.");
        }
        foreach (var rule in manifest.Packages)
        {
            var dependencies = rule.Dependencies ?? [];
            var dependencyKeys = dependencies.Select(DependencyKey).ToArray();
            if (dependencies.Any(dependency => string.IsNullOrWhiteSpace(dependency.Id) ||
                                               string.IsNullOrWhiteSpace(dependency.Version)) ||
                dependencyKeys.Distinct(StringComparer.Ordinal).Count() != dependencyKeys.Length)
            {
                throw new InvalidDataException($"Package dependencies for {rule.Id} must be complete and unique.");
            }
        }

        var packages = Directory.EnumerateFiles(packageDirectory, "*.nupkg", SearchOption.TopDirectoryOnly)
            .Where(path => !path.EndsWith(".snupkg", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
        if (packages.Count != manifest.Packages.Length)
        {
            throw new InvalidDataException($"Expected {manifest.Packages.Length} package files; found {packages.Count}.");
        }

        foreach (var rule in manifest.Packages)
        {
            var packageName = $"{rule.Id}.{version}.nupkg";
            if (!packages.TryGetValue(packageName, out var packagePath))
            {
                throw new InvalidDataException($"Missing package {packageName}.");
            }
            VerifyPackage(packagePath, version, rule);
        }
        Console.WriteLine($"Verified {packages.Count} packages at version {version} against {manifest.Packages.Length} manifest rules.");
        return 0;
    }

    private static void VerifyPackage(string packagePath, string version, PackageRule rule)
    {
        if (new FileInfo(packagePath).Length > MaximumPackageBytes)
        {
            throw new InvalidDataException($"Package exceeds {MaximumPackageBytes} bytes: {Path.GetFileName(packagePath)}.");
        }
        using var archive = ZipFile.OpenRead(packagePath);
        if (archive.Entries.Count is 0 or > MaximumEntries)
        {
            throw new InvalidDataException($"Package entry count is invalid: {Path.GetFileName(packagePath)}.");
        }
        long totalBytes = 0;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.StartsWith("/", StringComparison.Ordinal) ||
                name.Split('/').Any(segment => segment is "." or "..") ||
                !names.Add(name))
            {
                throw new InvalidDataException($"Unsafe or duplicate package path '{entry.FullName}'.");
            }
            if (entry.Length > MaximumEntryBytes || (totalBytes += entry.Length) > MaximumPackageBytes)
            {
                throw new InvalidDataException($"Package expanded content exceeds configured limits: {Path.GetFileName(packagePath)}.");
            }
        }

        var nuspecEntry = archive.Entries.SingleOrDefault(entry =>
            Path.GetFileName(entry.FullName).Equals($"{rule.Id}.nuspec", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException($"Package nuspec for {rule.Id} is missing.");
        XDocument document;
        using (var stream = nuspecEntry.Open())
        using (var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumEntryBytes
        }))
        {
            document = XDocument.Load(reader);
        }
        var metadata = document.Root?.Elements().SingleOrDefault(element => element.Name.LocalName == "metadata")
            ?? throw new InvalidDataException($"Package metadata for {rule.Id} is missing.");
        string? Value(string name) => metadata.Elements().SingleOrDefault(element => element.Name.LocalName == name)?.Value;
        if (!string.Equals(Value("id"), rule.Id, StringComparison.Ordinal) ||
            !string.Equals(Value("version"), version, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Package ID or version mismatch in {Path.GetFileName(packagePath)}.");
        }
        var license = metadata.Elements().SingleOrDefault(element => element.Name.LocalName == "license");
        if (rule.LicenseExpression != null &&
            (license?.Attribute("type")?.Value != "expression" ||
             !string.Equals(license.Value, rule.LicenseExpression, StringComparison.Ordinal)))
        {
            throw new InvalidDataException($"Package {rule.Id} has a missing or unexpected license expression.");
        }
        if (rule.RepositoryUrl != null)
        {
            var repository = metadata.Elements().SingleOrDefault(element => element.Name.LocalName == "repository");
            if (!string.Equals(repository?.Attribute("url")?.Value, rule.RepositoryUrl, StringComparison.Ordinal) ||
                (rule.RequireRepositoryCommit && string.IsNullOrWhiteSpace(repository?.Attribute("commit")?.Value)))
            {
                throw new InvalidDataException($"Package {rule.Id} has missing or unexpected repository metadata.");
            }
        }
        if (!names.Contains("README.md") || (rule.RequireLicenseFile && !names.Contains("LICENSE")))
        {
            throw new InvalidDataException($"Package {rule.Id} is missing a required README.md or LICENSE.");
        }
        foreach (var pattern in rule.RequiredFiles ?? [])
        {
            if (!names.Any(name => Matches(name, pattern)))
            {
                throw new InvalidDataException($"Package {rule.Id} is missing required path pattern '{pattern}'.");
            }
        }
        foreach (var pattern in rule.ForbiddenFiles ?? [])
        {
            if (names.Any(name => Matches(name, pattern)))
            {
                throw new InvalidDataException($"Package {rule.Id} contains forbidden path pattern '{pattern}'.");
            }
        }

        var dependencies = metadata.Elements().Where(element => element.Name.LocalName == "dependencies")
            .SelectMany(element => element.Descendants().Where(dependency => dependency.Name.LocalName == "dependency"))
            .ToArray();
        var actualDependencies = dependencies.Select(dependency => DependencyKey(
            dependency.Attribute("id")?.Value, dependency.Attribute("version")?.Value))
            .ToHashSet(StringComparer.Ordinal);
        var expectedDependencies = (rule.Dependencies ?? []).Select(DependencyKey)
            .ToHashSet(StringComparer.Ordinal);
        if (!actualDependencies.SetEquals(expectedDependencies))
        {
            throw new InvalidDataException($"Package {rule.Id} has missing or unexpected dependencies.");
        }
        if (rule.RequireSymbols)
        {
            var symbolPath = Path.ChangeExtension(packagePath, ".snupkg");
            if (!File.Exists(symbolPath))
            {
                throw new InvalidDataException($"Package {rule.Id} is missing its .snupkg.");
            }
            if (new FileInfo(symbolPath).Length > MaximumPackageBytes)
            {
                throw new InvalidDataException($"Symbol package exceeds {MaximumPackageBytes} bytes: {Path.GetFileName(symbolPath)}.");
            }
            using var symbols = ZipFile.OpenRead(symbolPath);
            if (symbols.Entries.Count is 0 or > MaximumEntries)
            {
                throw new InvalidDataException($"Symbol package for {rule.Id} has an invalid entry count.");
            }
            long symbolBytes = 0;
            var symbolNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in symbols.Entries)
            {
                var name = entry.FullName.Replace('\\', '/');
                if (name.StartsWith("/", StringComparison.Ordinal) ||
                    name.Split('/').Any(segment => segment is "." or "..") ||
                    !symbolNames.Add(name))
                {
                    throw new InvalidDataException($"Unsafe or duplicate symbol package path '{entry.FullName}'.");
                }
                if (entry.Length > MaximumEntryBytes || (symbolBytes += entry.Length) > MaximumPackageBytes)
                {
                    throw new InvalidDataException($"Symbol package expanded content exceeds configured limits: {Path.GetFileName(symbolPath)}.");
                }
            }
            if (!symbols.Entries.Any(entry => entry.FullName.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException($"Symbol package for {rule.Id} is missing portable PDBs.");
            }
        }
    }

    private static bool Matches(string path, string pattern)
    {
        var expression = "^" + Regex.Escape(pattern)
            .Replace(@"\*\*", ".*", StringComparison.Ordinal)
            .Replace(@"\*", "[^/]*", StringComparison.Ordinal)
            .Replace(@"\?", "[^/]", StringComparison.Ordinal) + "$";
        return Regex.IsMatch(path, expression, RegexOptions.CultureInvariant);
    }

    private static string DependencyKey(PackageDependency dependency) =>
        DependencyKey(dependency.Id, dependency.Version);

    private static string DependencyKey(string? id, string? version) =>
        $"{id?.ToUpperInvariant()}\0{version}";
}
