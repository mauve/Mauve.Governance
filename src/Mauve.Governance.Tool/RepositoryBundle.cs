using System.Reflection;
using Mauve.Governance.Templates;

namespace Mauve.Governance.Tool;

internal static class RepositoryProfiles
{
    internal const string Core = "core";
    internal const string Requirements = "core-requirements";
}

internal static class RepositoryBundle
{
    internal const string ToolManifestPath = ".config/dotnet-tools.json";
    internal const string ToolProjectPath = "src/Mauve.Governance.Tool/Mauve.Governance.Tool.csproj";
    internal static string Version => BundleCatalog.Version;
    internal static string ToolVersion { get; } = typeof(RepositoryBundle).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(attribute => attribute.Key == "GovernanceToolVersion").Value
        ?? throw new InvalidDataException("Governance Tool package version is missing.");

    internal static IReadOnlyDictionary<string, string> AllTemplates { get; } = BundleCatalog.Load(ToolVersion);
    internal static IReadOnlyList<string> EditableScaffoldPaths { get; } =
        BundleCatalog.Entries.Where(entry => entry.IsScaffold).Select(entry => entry.Path).ToArray();
    internal static IReadOnlyDictionary<string, string> ManagedTemplates { get; } =
        BundleCatalog.Entries.Where(entry => !entry.IsScaffold)
            .ToDictionary(entry => entry.Path, entry => AllTemplates[entry.Path], StringComparer.Ordinal);
    internal static IReadOnlySet<string> FrameworkManagedPaths { get; } =
        BundleCatalog.Entries.Where(entry => entry.IsFrameworkManaged).Select(entry => entry.Path)
            .ToHashSet(StringComparer.Ordinal);
    internal static IReadOnlySet<string> CustomizablePaths { get; } =
        BundleCatalog.Entries.Where(entry => entry.IsCustomizable).Select(entry => entry.Path)
            .ToHashSet(StringComparer.Ordinal);

    internal static void ValidateOwnership(OwnershipManifest manifest)
    {
        var sourceTool = manifest.ToolSource == "checkout";
        var historical = BundleCatalog.History.SingleOrDefault(bundle =>
            bundle.SchemaVersion == manifest.SchemaVersion && bundle.Version == manifest.BundleVersion);
        if (manifest.BundleVersion != Version || historical is not null && !MatchesCurrent(manifest, sourceTool))
        {
            if (historical is null)
            {
                throw new InvalidDataException("Governance bundle version is unknown or its ownership manifest was modified.");
            }
            var frameworkManagedPaths = historical.FrameworkManagedPaths.ToHashSet(StringComparer.Ordinal);
            var expectedHashes = historical.Hashes.Where(pair =>
                (!sourceTool || pair.Key != ToolManifestPath) &&
                (sourceTool || !frameworkManagedPaths.Contains(pair.Key)))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            if (manifest.ToolVersion != historical.ToolVersion ||
                !historical.Profiles.Contains(manifest.Profile ?? RepositoryProfiles.Core, StringComparer.Ordinal) ||
                sourceTool && !historical.Hashes.ContainsKey(ToolManifestPath) ||
                manifest.Files.Length != expectedHashes.Count || manifest.Files.Any(file =>
                    sourceTool && file.Path == ToolManifestPath ||
                    !expectedHashes.TryGetValue(file.Path, out var hash) || file.Sha256 != hash))
            {
                throw new InvalidDataException("Governance bundle version is unknown or its ownership manifest was modified.");
            }
            ValidateBases(manifest, historical.MergePaths);
            if (System.Version.Parse(manifest.BundleVersion) > System.Version.Parse(Version))
            {
                throw new InvalidDataException("Downgrading a Governance bundle is not supported.");
            }
            return;
        }

        if (manifest.SchemaVersion != 3 || manifest.ToolVersion is null)
        {
            throw new InvalidDataException("Current Governance bundle must identify the Tool used to render it.");
        }
        if (System.Version.Parse(manifest.ToolVersion) > System.Version.Parse(ToolVersion))
        {
            throw new InvalidDataException("Downgrading a Governance Tool is not supported.");
        }
        if (!MatchesCurrent(manifest, sourceTool))
        {
            throw new InvalidDataException("Ownership manifest hashes do not match the installed bundle.");
        }
        ValidateBases(manifest, CustomizablePaths);
    }

    private static bool MatchesCurrent(OwnershipManifest manifest, bool sourceTool)
    {
        if (manifest.SchemaVersion != 3 || manifest.ToolVersion is null)
        {
            return false;
        }
        var rendered = BundleCatalog.Load(manifest.ToolVersion);
        var expectedTemplates = sourceTool ? ManagedTemplates : ManagedTemplates
            .Where(item => !FrameworkManagedPaths.Contains(item.Key))
            .ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
        return manifest.Files.Length == expectedTemplates.Count - (sourceTool ? 1 : 0) && !manifest.Files.Any(file =>
            sourceTool && file.Path == ToolManifestPath ||
            !expectedTemplates.ContainsKey(file.Path) || file.Sha256 != BundleCatalog.Hash(rendered[file.Path]));
    }

    private static void ValidateBases(OwnershipManifest manifest, IEnumerable<string> mergePaths)
    {
        var customizable = mergePaths.ToHashSet(StringComparer.Ordinal);
        foreach (var file in manifest.Files)
        {
            var expected = manifest.SchemaVersion == 3 && customizable.Contains(file.Path)
                ? CustomizationRules.BasePath(file.Path) : null;
            if (file.BasePath != expected)
            {
                throw new InvalidDataException("Ownership manifest customization metadata differs from its catalog.");
            }
        }
    }
}
