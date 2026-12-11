using System.Security.Cryptography;
using System.Text;

namespace Mauve.Governance.Templates;

internal enum TemplateCapability { Managed, FrameworkManaged, Scaffold, Merge, MergeWithCompanion }
internal sealed record TemplateEntry(string Path, string Sha256, TemplateCapability Capability, bool UsesToolVersion)
{
    internal bool IsScaffold => Capability == TemplateCapability.Scaffold;
    internal bool IsFrameworkManaged => Capability == TemplateCapability.FrameworkManaged;
    internal bool IsCustomizable => Capability is TemplateCapability.Merge or TemplateCapability.MergeWithCompanion;
    internal string? CompanionPath => Capability == TemplateCapability.MergeWithCompanion ? ".globalconfig" : null;
    internal string? ExtensionStrategy => CompanionPath is not null ? "editorconfig-additive-globalconfig" : null;
}
internal sealed record HistoricalBundle(int SchemaVersion, string Version, string[] Profiles,
    IReadOnlyDictionary<string, string> Hashes)
{
    internal string? ToolVersion { get; init; }
    internal string[] MergePaths { get; init; } = [];
    internal string[] FrameworkManagedPaths { get; init; } = [];
}

internal static partial class BundleCatalog
{
    internal const string ResourcePrefix = "GovernanceTemplate/";
    internal const string ToolVersionPlaceholder = "{{TOOL_VERSION}}";

    internal static IReadOnlyDictionary<string, string> Load(string toolVersion)
    {
        if (!System.Version.TryParse(toolVersion, out var version) || version.Build < 0 ||
            version.Revision >= 0 || version.ToString() != toolVersion)
        {
            throw new InvalidDataException("Governance Tool version must be a three-part release version.");
        }
        var assembly = typeof(BundleCatalog).Assembly;
        var expected = Entries.Select(entry => ResourcePrefix + entry.Path).ToHashSet(StringComparer.Ordinal);
        var actual = assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);
        if (!actual.SetEquals(expected))
        {
            throw new InvalidDataException("Embedded Governance templates do not match the generated catalog.");
        }
        var templates = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in Entries)
        {
            using var stream = assembly.GetManifestResourceStream(ResourcePrefix + entry.Path)
                ?? throw new InvalidDataException($"Managed Governance template '{entry.Path}' is missing.");
            using var reader = new StreamReader(stream, new UTF8Encoding(false, true),
                detectEncodingFromByteOrderMarks: true);
            var content = reader.ReadToEnd();
            if (Hash(content) != entry.Sha256 ||
                content.Contains(ToolVersionPlaceholder, StringComparison.Ordinal) != entry.UsesToolVersion)
            {
                throw new InvalidDataException($"Managed Governance template '{entry.Path}' differs from its catalog.");
            }
            templates.Add(entry.Path, content.Replace(ToolVersionPlaceholder, toolVersion, StringComparison.Ordinal));
        }
        return templates;
    }

    internal static string Hash(string content) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
}
