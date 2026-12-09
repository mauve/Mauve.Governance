using System.Security.Cryptography;
using Mauve.Governance.Templates;

namespace Mauve.Governance.Tool;

internal sealed record RepositoryChange(string Path, string Content);
internal sealed record RepositoryChangePlan(string ManifestFile, string ManifestText, bool ManifestChanged,
    IReadOnlyList<RepositoryChange> ManagedChanges, IReadOnlyList<string> RetiredFiles)
{
    internal bool HasChanges => ManagedChanges.Count != 0 || RetiredFiles.Count != 0 || ManifestChanged;

    internal int Reconcile(IReadOnlyList<RepositoryChange> scaffolds, bool check)
    {
        if (check)
        {
            Console.WriteLine($"{ManagedChanges.Count + RetiredFiles.Count} managed files and {scaffolds.Count} editable scaffolds would change; manifest change: {ManifestChanged}.");
            return HasChanges || scaffolds.Count != 0 ? 1 : 0;
        }
        foreach (var change in ManagedChanges.Concat(scaffolds))
        {
            RepositoryFiles.WriteAtomic(change.Path, change.Content);
        }
        foreach (var path in RetiredFiles)
        {
            File.Delete(path);
        }
        if (ManifestChanged)
        {
            RepositoryFiles.WriteAtomic(ManifestFile, ManifestText);
        }
        Console.WriteLine($"Governance {RepositoryBundle.Version}: applied {ManagedChanges.Count + RetiredFiles.Count} managed file changes and {scaffolds.Count} editable scaffolds.");
        return 0;
    }
}

internal static class RepositoryReconciliation
{
    internal static RepositoryChangePlan Plan(RepositoryState state, string profile, bool useSourceTool = false)
    {
        var sourceTool = useSourceTool || state.Manifest?.ToolSource == "checkout";
        if (sourceTool && !File.Exists(RepositoryFiles.Resolve(state.Root, RepositoryBundle.ToolProjectPath)))
        {
            throw new InvalidDataException("Checkout Tool requires " + RepositoryBundle.ToolProjectPath + ".");
        }
        var owned = state.Manifest?.Files.ToDictionary(file => file.Path, StringComparer.Ordinal) ??
            new Dictionary<string, OwnedFile>(StringComparer.Ordinal);
        if (owned.Keys.Any(path => !RepositoryBundle.ManagedTemplates.ContainsKey(path) &&
            !BundleCatalog.RetiredPaths.Contains(path, StringComparer.Ordinal)))
        {
            throw new InvalidDataException("Ownership manifest contains paths from an unsupported bundle; manual migration is required.");
        }

        var retiredFiles = new List<string>();
        if (sourceTool)
        {
            var toolManifest = RepositoryFiles.Resolve(state.Root, RepositoryBundle.ToolManifestPath);
            if (Directory.Exists(toolManifest))
            {
                throw new InvalidDataException("Tool manifest path is a directory.");
            }
            if (File.Exists(toolManifest))
            {
                if (!owned.TryGetValue(RepositoryBundle.ToolManifestPath, out var toolFile) ||
                    new FileInfo(toolManifest).Length > 1024 * 1024 ||
                    Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(toolManifest))) != toolFile.Sha256)
                {
                    throw new InvalidDataException("Tool manifest is unmanaged or modified; resolve it before using the checkout Tool.");
                }
                retiredFiles.Add(toolManifest);
            }
        }
        foreach (var path in BundleCatalog.RetiredPaths)
        {
            if (!owned.TryGetValue(path, out var retired))
            {
                continue;
            }
            var destination = RepositoryFiles.Resolve(state.Root, path);
            if (Directory.Exists(destination))
            {
                throw new InvalidDataException($"Retired managed path '{path}' is a directory.");
            }
            if (File.Exists(destination))
            {
                if (new FileInfo(destination).Length > 1024 * 1024 ||
                    Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(destination))) != retired.Sha256)
                {
                    throw new InvalidDataException($"Retired managed path '{path}' was modified; resolve it before migration.");
                }
                retiredFiles.Add(destination);
            }
        }

        var changes = new List<RepositoryChange>();
        foreach (var (path, content) in RepositoryBundle.ManagedTemplates)
        {
            if (sourceTool && path == RepositoryBundle.ToolManifestPath)
            {
                continue;
            }
            var destination = RepositoryFiles.Resolve(state.Root, path);
            if (Directory.Exists(destination))
            {
                throw new InvalidDataException($"Managed path '{path}' is a directory.");
            }
            if (File.Exists(destination) && !owned.ContainsKey(path))
            {
                throw new InvalidDataException($"Unmanaged file at '{path}'; explicit adoption is required.");
            }
            if (!File.Exists(destination))
            {
                changes.Add(new(destination, content));
            }
            else
            {
                if (new FileInfo(destination).Length > 1024 * 1024)
                {
                    throw new InvalidDataException($"Managed file '{path}' is too large.");
                }
                if (File.ReadAllText(destination) != content)
                {
                    changes.Add(new(destination, content));
                }
            }
        }

        var manifest = new OwnershipManifest(2, RepositoryBundle.Version, RepositoryBundle.ManagedTemplates
            .Where(item => !sourceTool || item.Key != RepositoryBundle.ToolManifestPath)
            .Select(item => new OwnedFile(item.Key, BundleCatalog.Hash(item.Value))).ToArray(),
            profile, RepositoryBundle.ToolVersion, sourceTool ? "checkout" : null);
        var text = OwnershipManifestStore.Serialize(manifest);
        return new(state.ManifestFile, text,
            !File.Exists(state.ManifestFile) || File.ReadAllText(state.ManifestFile) != text,
            changes, retiredFiles);
    }

    internal static IReadOnlyList<RepositoryChange> PlanScaffolds(string root)
    {
        var changes = new List<RepositoryChange>();
        foreach (var path in RepositoryBundle.EditableScaffoldPaths)
        {
            var destination = RepositoryFiles.Resolve(root, path);
            if (Directory.Exists(destination))
            {
                throw new InvalidDataException($"Scaffold path '{path}' is a directory.");
            }
            if (!File.Exists(destination))
            {
                changes.Add(new(destination, RepositoryBundle.AllTemplates[path]));
            }
        }
        return changes;
    }
}
