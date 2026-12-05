using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Mauve.Cli.Declarations;

namespace Mauve.Governance.Tool;

[CliCommand("evidence", Description = "Create a license inventory and SPDX SBOM from release packages and dependency reports.")]
internal sealed partial class ReleaseEvidenceCommand
{
    private static readonly Regex IdentityPattern = new(
        @"\A[A-Za-z0-9][A-Za-z0-9._-]*\z", RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions OutputOptions = new() { WriteIndented = true };

    [CliArgument("directory", Description = "Release directory containing packages and dependency reports.")]
    public string ReleaseDirectory { get; init; } = "";

    [CliOption("cache", IsRequired = true, Description = "NuGet global packages directory used by the restore.")]
    public string Cache { get; init; } = "";

    [CliOption("manifest", IsRequired = true, Description = "Package manifest describing the release package IDs.")]
    public string Manifest { get; init; } = "";

    [CliOption("version", IsRequired = true, Description = "Exact release package version.")]
    public string Version { get; init; } = "";

    [CliOption("name", IsRequired = true, Description = "Human-readable release name.")]
    public string Name { get; init; } = "";

    [CliOption("repository", IsRequired = true, Description = "HTTPS repository URL used as the SPDX namespace.")]
    public string Repository { get; init; } = "";

    [CliHandler]
    internal int ExecuteCommand() =>
        CommandErrors.Execute(() => Run(ReleaseDirectory, Cache, Manifest, Version, Name, Repository));

    private static int Run(string directory, string cache, string manifestPath, string version, string name, string repository)
    {
        ValidateIdentity(version, "version");
        if (string.IsNullOrWhiteSpace(name) || !Uri.TryCreate(repository, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new InvalidDataException("A release name and HTTPS repository URL are required.");
        }
        using var manifest = ReadJson(manifestPath);
        using var inventory = ReadJson(Path.Combine(directory, "dependencies.json"));
        using var vulnerabilities = ReadJson(Path.Combine(directory, "vulnerabilities.json"));
        if (Number(manifest.RootElement, "schemaVersion") != 1 ||
            Number(inventory.RootElement, "version") != 1 || Number(vulnerabilities.RootElement, "version") != 1)
        {
            throw new InvalidDataException("Unsupported manifest or .NET package inventory format.");
        }
        var releasePackages = Array(manifest.RootElement, "packages")
            .Select(item => (Id: Text(item, "id"),
                Version: item.ValueKind == JsonValueKind.Object &&
                         item.TryGetProperty("expectedVersion", out var expectedVersion)
                    ? expectedVersion.ValueKind == JsonValueKind.String
                        ? expectedVersion.GetString()!
                        : throw new InvalidDataException("Invalid package expectedVersion.")
                    : version))
            .ToArray();
        if (releasePackages.Length == 0 ||
            releasePackages.Select(item => item.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != releasePackages.Length)
        {
            throw new InvalidDataException("The package manifest must contain unique package IDs.");
        }
        if (Inventory(vulnerabilities.RootElement).Any())
        {
            throw new InvalidDataException("Dependency vulnerability findings require review and remediation.");
        }

        var components = new List<Component>();
        var componentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, packageVersion) in releasePackages.OrderBy(item => item.Id, StringComparer.Ordinal))
        {
            ValidateIdentity(id, "package ID");
            ValidateIdentity(packageVersion, "package version");
            var path = Path.Combine(directory, $"{id}.{packageVersion}.nupkg");
            var component = ReadComponent(path, id, packageVersion, requireExpression: true);
            components.Add(component);
            componentIds.Add(Key(id, packageVersion));
        }
        foreach (var (id, dependencyVersion) in Inventory(inventory.RootElement)
                     .DistinctBy(item => Key(item.Id, item.Version), StringComparer.OrdinalIgnoreCase)
                     .OrderBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(item => item.Version, StringComparer.Ordinal))
        {
            ValidateIdentity(id, "package ID");
            ValidateIdentity(dependencyVersion, "version");
            if (!componentIds.Add(Key(id, dependencyVersion)))
            {
                continue;
            }
            var lowerId = id.ToLowerInvariant();
            var lowerVersion = dependencyVersion.ToLowerInvariant();
            var path = Path.Combine(cache, lowerId, lowerVersion, $"{lowerId}.{lowerVersion}.nupkg");
            components.Add(ReadComponent(path, id, dependencyVersion, requireExpression: false));
        }

        var ids = components.ToDictionary(component => Key(component.Id, component.Version),
            component => component.SpdxId, StringComparer.OrdinalIgnoreCase);
        var relationships = new List<object>();
        foreach (var component in components)
        {
            relationships.Add(Relationship("SPDXRef-DOCUMENT", "DESCRIBES", component.SpdxId));
        }
        foreach (var component in components.Take(releasePackages.Length))
        {
            foreach (var dependency in component.Dependencies)
            {
                if (ids.TryGetValue(Key(dependency.Id, dependency.Version), out var target))
                {
                    relationships.Add(Relationship(component.SpdxId, "DEPENDS_ON", target));
                }
            }
        }
        var hashes = string.Concat(components.Select(component => component.Hash).Order(StringComparer.Ordinal));
        var identity = Hash(Encoding.UTF8.GetBytes(hashes));
        var document = new
        {
            spdxVersion = "SPDX-2.3",
            dataLicense = "CC0-1.0",
            SPDXID = "SPDXRef-DOCUMENT",
            name = $"{name} {version}",
            documentNamespace = $"{repository.TrimEnd('/')}/spdx/{version}/{identity}",
            creationInfo = new
            {
                creators = new[] { "Tool: Mauve.Governance release-evidence" },
                created = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture)
            },
            packages = components.Select(component => component.Package).ToArray(),
            relationships
        };
        WriteJson(Path.Combine(directory, "licenses.json"), components.Select(component => component.License).ToArray());
        WriteJson(Path.Combine(directory, "sbom.spdx.json"), document);
        Console.WriteLine($"Created release evidence for {components.Count} packages.");
        return 0;
    }

    private static JsonDocument ReadJson(string path) => JsonDocument.Parse(File.ReadAllBytes(path));

    private static int Number(JsonElement parent, string property) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
            ? number : throw new InvalidDataException($"Missing or invalid '{property}'.");

    private static string Text(JsonElement parent, string property) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()! : throw new InvalidDataException($"Missing or invalid '{property}'.");

    private static JsonElement.ArrayEnumerator Array(JsonElement parent, string property) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray() : throw new InvalidDataException($"Missing or invalid '{property}' array.");

    private static IEnumerable<(string Id, string Version)> Inventory(JsonElement root)
    {
        foreach (var project in Array(root, "projects"))
        {
            if (project.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException("Invalid package inventory project.");
            }
            _ = Text(project, "path");
            if (!project.TryGetProperty("frameworks", out _))
            {
                continue;
            }
            foreach (var framework in Array(project, "frameworks"))
            {
                if (framework.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException("Invalid package inventory framework.");
                }
                _ = Text(framework, "framework");
                foreach (var field in new[] { "topLevelPackages", "transitivePackages" })
                {
                    if (!framework.TryGetProperty(field, out _))
                    {
                        continue;
                    }
                    foreach (var package in Array(framework, field))
                    {
                        yield return (Text(package, "id"), Text(package, "resolvedVersion"));
                    }
                }
            }
        }
    }

    private static Component ReadComponent(string path, string id, string version, bool requireExpression)
    {
        using var archive = ZipFile.OpenRead(path);
        var nuspecs = archive.Entries.Where(entry => entry.FullName.EndsWith(".nuspec", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (nuspecs.Length != 1 || nuspecs[0].Length > 1024 * 1024)
        {
            throw new InvalidDataException($"Expected one bounded nuspec in {Path.GetFileName(path)}.");
        }
        using var stream = nuspecs[0].Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 1024 * 1024
        });
        var root = XDocument.Load(reader).Root;
        var metadata = root?.Elements().SingleOrDefault(element => element.Name.LocalName == "metadata")
            ?? throw new InvalidDataException($"Missing package metadata in {path}.");
        XElement? Element(string elementName) => metadata.Elements().SingleOrDefault(element => element.Name.LocalName == elementName);
        if (!string.Equals(Element("id")?.Value, id, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Element("version")?.Value, version, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Package identity mismatch in {path}.");
        }
        var license = Element("license");
        var expression = license?.Attribute("type")?.Value == "expression" ? license.Value.Trim() : null;
        if (string.IsNullOrWhiteSpace(expression))
        {
            expression = null;
        }
        if (requireExpression && string.IsNullOrWhiteSpace(expression))
        {
            throw new InvalidDataException($"{id} {version} needs an SPDX license expression.");
        }
        var spdxId = $"SPDXRef-Package-{Hash(Encoding.UTF8.GetBytes($"{id.ToLowerInvariant()}@{version.ToLowerInvariant()}"))[..16]}";
        using var packageFile = File.OpenRead(path);
        var hash = Convert.ToHexStringLower(SHA256.HashData(packageFile));
        var package = new
        {
            SPDXID = spdxId,
            name = id,
            versionInfo = version,
            downloadLocation = "NOASSERTION",
            filesAnalyzed = false,
            checksums = new[] { new { algorithm = "SHA256", checksumValue = hash } },
            licenseConcluded = "NOASSERTION",
            licenseDeclared = expression ?? "NOASSERTION",
            copyrightText = "NOASSERTION",
            externalRefs = new[] { new { referenceCategory = "PACKAGE-MANAGER", referenceType = "purl", referenceLocator = $"pkg:nuget/{id}@{version}" } }
        };
        var licenseRecord = new { id, version, license = Metadata(license), licenseUrl = Metadata(Element("licenseUrl")) };
        var dependencies = metadata.Descendants().Where(element => element.Name.LocalName == "dependency")
            .Select(element => (Id: element.Attribute("id")?.Value ?? "", Version: (element.Attribute("version")?.Value ?? "").Trim('[', ']')))
            .Where(item => item.Id.Length != 0 && item.Version.Length != 0).Distinct().ToArray();
        return new Component(id, version, spdxId, hash, package, licenseRecord, dependencies);
    }

    private static object? Metadata(XElement? element) => element == null ? null : new
    {
        value = element.Value.Trim(),
        attributes = element.Attributes().ToDictionary(attribute => attribute.Name.LocalName, attribute => attribute.Value)
    };

    private static object Relationship(string source, string type, string target) =>
        new { spdxElementId = source, relationshipType = type, relatedSpdxElement = target };
    private static string Key(string id, string version) => $"{id}\0{version}";
    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static void WriteJson(string path, object value) =>
        File.WriteAllText(path, JsonSerializer.Serialize(value, OutputOptions) + "\n", new UTF8Encoding(false));
    private static void ValidateIdentity(string value, string description)
    {
        if (!IdentityPattern.IsMatch(value) || value.Contains("..", StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Invalid {description}: {value}");
        }
    }

    private sealed record Component(string Id, string Version, string SpdxId, string Hash,
        object Package, object License, (string Id, string Version)[] Dependencies);
}
