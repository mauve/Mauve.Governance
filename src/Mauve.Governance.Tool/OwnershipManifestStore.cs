using System.Text.Json;
using System.Text.Json.Serialization;
using Mauve.Governance.Templates;

namespace Mauve.Governance.Tool;

internal sealed record OwnedFile(string Path, string Sha256,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BasePath = null);
internal sealed record OwnershipManifest(int SchemaVersion, string BundleVersion, OwnedFile[] Files,
    string? Profile = null, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ToolVersion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ToolSource = null);

[JsonSerializable(typeof(OwnershipManifest))]
internal sealed partial class ManifestJsonContext : JsonSerializerContext;

internal static class OwnershipManifestStore
{
    internal const string ManifestPath = ".mauve-governance/manifest.json";
    private static readonly ManifestJsonContext ReadableContext =
        new(new JsonSerializerOptions { WriteIndented = true, IndentSize = 2 });

    internal static string Serialize(OwnershipManifest manifest) =>
        JsonSerializer.Serialize(manifest, ReadableContext.OwnershipManifest) + "\n";

    internal static OwnershipManifest Load(string path)
    {
        if (new FileInfo(path).Length > 1024 * 1024)
        {
            throw new InvalidDataException("Governance ownership manifest is too large.");
        }

        return Parse(CustomizationRules.ReadText(path));
    }

    internal static OwnershipManifest Parse(string text)
    {
        var json = text.StartsWith('\uFEFF') ? text[1..] : text;
        using (var document = JsonDocument.Parse(json))
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !HasOnlyProperties(root, ["SchemaVersion", "BundleVersion", "Files", "Profile", "ToolVersion", "ToolSource"]) ||
                !root.TryGetProperty("Files", out var files) ||
                files.ValueKind != JsonValueKind.Array ||
                files.EnumerateArray().Any(file => file.ValueKind != JsonValueKind.Object ||
                    !HasOnlyProperties(file, ["Path", "Sha256", "BasePath"])))
            {
                throw new InvalidDataException("Governance ownership manifest has unknown or malformed fields.");
            }
        }
        var manifest = JsonSerializer.Deserialize(json, ManifestJsonContext.Default.OwnershipManifest)
            ?? throw new InvalidDataException("Governance ownership manifest is empty.");
        if (manifest.SchemaVersion is not (1 or 2 or 3) ||
            manifest.SchemaVersion >= 2 && (manifest.Profile is null || !SupportedProfile(manifest.Profile)) ||
            string.IsNullOrWhiteSpace(manifest.BundleVersion) ||
            manifest.ToolSource is not (null or "checkout") ||
            manifest.Files is null || manifest.Files.Length > 1000 ||
            manifest.Files.Any(static item => item is null || item.Path is null ||
                item.Sha256 is not { Length: 64 } || !item.Sha256.All(Uri.IsHexDigit)) ||
            manifest.Files.Select(static item => item.Path).Distinct(StringComparer.Ordinal).Count() != manifest.Files.Length)
        {
            throw new InvalidDataException("Governance ownership manifest schema is invalid.");
        }

        return manifest;
    }

    internal static string CurrentProfile(string root) =>
        Load(RepositoryFiles.Resolve(Path.GetFullPath(root), ManifestPath)).Profile ?? RepositoryProfiles.Core;

    internal static bool SupportedProfile(string profile) =>
        BundleCatalog.Profiles.Contains(profile, StringComparer.Ordinal);

    private static bool HasOnlyProperties(JsonElement element, string[] allowed)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return element.EnumerateObject().All(property =>
            allowed.Contains(property.Name, StringComparer.Ordinal) && seen.Add(property.Name));
    }

}
