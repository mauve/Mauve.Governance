using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Mauve.Cli.Declarations;

namespace Mauve.Governance.Tool;

[CliCommand("verify", Description = "Validate package sets and contents against a JSON manifest.")]
internal sealed partial class VerifyPackagesCommand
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
        public string? ExpectedVersion { get; set; }
        public bool RequireSymbols { get; set; }
        public bool RequireRepositoryCommit { get; set; }
        public string? RepositoryUrl { get; set; }
        public string? LicenseExpression { get; set; }
        public bool RequireLicenseFile { get; set; } = true;
        public string[]? RequiredFiles { get; set; }
        public string[]? ForbiddenFiles { get; set; }
        public PackageDependency[]? Dependencies { get; set; }
        public PackageDependency[]? DepsJsonDependencies { get; set; }
    }

    private sealed class PackageDependency
    {
        public string? Id { get; set; }
        public string? Version { get; set; }
    }

    [CliArgument("directory", Description = "Directory containing the packages to inspect.")]
    public string PackageDirectory { get; init; } = "";

    [CliArgument("version", Description = "Fallback expected package version; a manifest rule may override it.")]
    public string PackageVersion { get; init; } = "";

    [CliArgument("manifest", Description = "Versioned JSON rules manifest describing the complete package set.")]
    public string Manifest { get; init; } = "";

    [CliHandler]
    internal int ExecuteCommand() =>
        CommandErrors.Execute(() => Run(PackageDirectory, PackageVersion, Manifest));

    private static int Run(string directory, string version, string manifestPath)
    {
        ValidatePackageVersion(version, "Package version");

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
            if (rule.ExpectedVersion != null)
            {
                ValidatePackageVersion(rule.ExpectedVersion, $"Expected version for {rule.Id}");
            }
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
            var packageVersion = rule.ExpectedVersion ?? version;
            var packageName = $"{rule.Id}.{packageVersion}.nupkg";
            if (!packages.TryGetValue(packageName, out var packagePath))
            {
                throw new InvalidDataException($"Missing package {packageName}.");
            }
            VerifyPackage(packagePath, packageVersion, rule);
        }
        Console.WriteLine($"Verified {packages.Count} packages against {manifest.Packages.Length} manifest rules.");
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
        var depsJsonDependencies = rule.DepsJsonDependencies ?? [];
        if (depsJsonDependencies.Length > 0)
        {
            if (depsJsonDependencies.Any(dependency => string.IsNullOrWhiteSpace(dependency.Id) ||
                                                       string.IsNullOrWhiteSpace(dependency.Version)) ||
                depsJsonDependencies.Select(DependencyKey).Distinct(StringComparer.Ordinal).Count() != depsJsonDependencies.Length)
            {
                throw new InvalidDataException($"deps.json dependencies for {rule.Id} must be complete and unique.");
            }
            foreach (var dependency in depsJsonDependencies)
            {
                ValidatePackageVersion(dependency.Version!, $"Expected deps.json dependency version for {dependency.Id}");
            }
            var depsFiles = archive.Entries.Where(entry =>
                entry.FullName.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (depsFiles.Length == 0)
            {
                throw new InvalidDataException($"Package {rule.Id} is missing required deps.json files.");
            }
            foreach (var depsFile in depsFiles)
            {
                if (depsFile.Length > MaximumManifestBytes)
                {
                    throw new InvalidDataException($"Package dependency manifest is too large: {depsFile.FullName}.");
                }
                using var depsStream = depsFile.Open();
                using var deps = JsonDocument.Parse(depsStream, new JsonDocumentOptions { MaxDepth = 64 });
                if (!deps.RootElement.TryGetProperty("libraries", out var libraries) ||
                    libraries.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException($"Package dependency manifest is missing libraries: {depsFile.FullName}.");
                }
                foreach (var dependency in depsJsonDependencies)
                {
                    var exactLibrary = $"{dependency.Id}/{dependency.Version}";
                    if (!libraries.EnumerateObject().Any(library =>
                            string.Equals(library.Name, exactLibrary, StringComparison.OrdinalIgnoreCase)))
                    {
                        throw new InvalidDataException(
                            $"Package {rule.Id} deps.json is missing exact dependency {exactLibrary}.");
                    }
                }
            }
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

    private static string DependencyKey(string? id, string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return $"{id?.ToUpperInvariant()}\0";
        }
        return $"{id?.ToUpperInvariant()}\0{NormalizeDependencyVersion(version)}";
    }

    private static string NormalizeDependencyVersion(string value)
    {
        var version = value.Trim();
        if (version.Length == 0)
        {
            throw new InvalidDataException("Package dependency versions must not be empty.");
        }
        if (version[0] is not ('[' or '('))
        {
            ValidatePackageVersion(version, "Package dependency version");
            return $"[{version},)";
        }
        if (version.Length < 3 || version[^1] is not (']' or ')'))
        {
            throw new InvalidDataException($"Invalid NuGet dependency version range '{value}'.");
        }

        var body = version[1..^1];
        var separator = body.IndexOf(',');
        if (separator < 0)
        {
            if (version[0] != '[' || version[^1] != ']')
            {
                throw new InvalidDataException($"Invalid NuGet dependency version range '{value}'.");
            }
            ValidatePackageVersion(body, "Package dependency version");
            return $"[{body}]";
        }
        if (body.IndexOf(',', separator + 1) >= 0)
        {
            throw new InvalidDataException($"Invalid NuGet dependency version range '{value}'.");
        }

        var minimum = body[..separator].Trim();
        var maximum = body[(separator + 1)..].Trim();
        if (minimum.Length == 0 && maximum.Length == 0 ||
            minimum.Length == 0 && version[0] == '[' ||
            maximum.Length == 0 && version[^1] == ']')
        {
            throw new InvalidDataException($"Invalid NuGet dependency version range '{value}'.");
        }
        if (minimum.Length != 0)
        {
            ValidatePackageVersion(minimum, "Package dependency range minimum");
        }
        if (maximum.Length != 0)
        {
            ValidatePackageVersion(maximum, "Package dependency range maximum");
        }
        return $"{version[0]}{minimum},{maximum}{version[^1]}";
    }

    private static void ValidatePackageVersion(string version, string description)
    {
        var match = PackageVersionPattern.Match(version);
        if (!match.Success || match.Groups[4].Value.Split('.',
                StringSplitOptions.RemoveEmptyEntries).Any(component =>
                component.All(char.IsAsciiDigit) && component.Length > 1 && component[0] == '0'))
        {
            throw new InvalidDataException($"{description} must be a SemVer version without build metadata.");
        }
    }
}
