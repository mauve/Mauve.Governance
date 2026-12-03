using System.CommandLine;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Mauve.Governance.Tool;

internal static class ReleaseEvidenceCommand
{
    private static readonly Regex IdentityPattern = new(
        @"\A[A-Za-z0-9][A-Za-z0-9._-]*\z", RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions OutputOptions = new() { WriteIndented = true };

    public static Command Create()
    {
        var directory = Required("--directory", "Release directory containing packages and dependency reports.");
        var cache = Required("--package-cache", "NuGet global packages directory used by the restore.");
        var manifest = Required("--manifest", "Package manifest describing the release package IDs.");
        var version = Required("--version", "Exact release package version.");
        var name = Required("--name", "Human-readable release name.");
        var repository = Required("--repository", "HTTPS repository URL used as the SPDX namespace.");
        var command = new Command("release-evidence", "Create a license inventory and SPDX SBOM from release packages and dependency reports.");
        foreach (var option in new[] { directory, cache, manifest, version, name, repository })
        {
            command.Options.Add(option);
        }
        command.SetAction(parse => CommandErrors.Execute(() => Run(
            parse.GetValue(directory)!, parse.GetValue(cache)!, parse.GetValue(manifest)!,
            parse.GetValue(version)!, parse.GetValue(name)!, parse.GetValue(repository)!)));
        return command;
    }

    private static Option<string> Required(string name, string description) =>
        new(name) { Description = description, Required = true };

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
        var releaseIds = Array(manifest.RootElement, "packages").Select(item => Text(item, "id")).ToArray();
        if (releaseIds.Length == 0 || releaseIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() != releaseIds.Length)
        {
            throw new InvalidDataException("The package manifest must contain unique package IDs.");
        }
        if (Inventory(vulnerabilities.RootElement).Any())
        {
            throw new InvalidDataException("Dependency vulnerability findings require review and remediation.");
        }

        var components = new List<Component>();
        var componentIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in releaseIds.OrderBy(value => value, StringComparer.Ordinal))
        {
            ValidateIdentity(id, "package ID");
            var path = Path.Combine(directory, $"{id}.{version}.nupkg");
            var component = ReadComponent(path, id, version, requireExpression: true);
            components.Add(component);
            componentIds.Add(Key(id, version));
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
        foreach (var component in components.Take(releaseIds.Length))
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
