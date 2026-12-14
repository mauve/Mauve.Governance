using System.Security.Cryptography;
using Mauve.Governance.Templates;

namespace Mauve.Governance.Tool;

internal sealed record RepositoryChange(string Path, string Content);
internal sealed record RepositoryChangePlan(string ManifestFile, string ManifestText, bool ManifestChanged,
    IReadOnlyList<RepositoryChange> ManagedChanges, IReadOnlyList<string> RetiredFiles)
{
    internal IReadOnlyDictionary<string, string?> Inputs { get; init; } = new Dictionary<string, string?>();
    internal IReadOnlyList<string> DriftedPaths { get; init; } = [];
    internal bool HasChanges => ManagedChanges.Count != 0 || RetiredFiles.Count != 0 || ManifestChanged;

    internal int Reconcile(IReadOnlyList<RepositoryChange> scaffolds, bool check)
    {
        if (check)
        {
            Console.WriteLine($"{ManagedChanges.Count + RetiredFiles.Count} managed files and {scaffolds.Count} editable scaffolds would change; manifest change: {ManifestChanged}.");
            var root = Path.GetDirectoryName(Path.GetDirectoryName(ManifestFile))!;
            var affectedPaths = ManagedChanges.Select(change => change.Path)
                .Concat(RetiredFiles)
                .Concat(scaffolds.Select(change => change.Path))
                .Append(ManifestChanged ? ManifestFile : null)
                .Where(path => path is not null)
                .Select(path => Path.GetRelativePath(root, path!))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal)
                .Select(path => path.Replace('\\', '/'));
            var affected = string.Join(", ", affectedPaths);
            Console.WriteLine(affected.Length == 0
                ? "Affected paths: none."
                : $"Affected paths: {affected}.");
            var drifted = string.Join(", ", DriftedPaths
                .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal));
            Console.WriteLine(drifted.Length == 0
                ? "Drifted managed paths: none."
                : $"Drifted managed paths: {drifted}.");
            return HasChanges || scaffolds.Count != 0 ? 1 : 0;
        }
        RepositoryTransaction.Apply(this, scaffolds);
        Console.WriteLine($"Governance {RepositoryBundle.Version}: applied {ManagedChanges.Count + RetiredFiles.Count} managed file changes and {scaffolds.Count} editable scaffolds.");
        if (DriftedPaths.Count != 0)
        {
            var root = Path.GetDirectoryName(Path.GetDirectoryName(ManifestFile))!;
            Console.WriteLine("Drifted paths authorized for replacement or migration: " +
                string.Join(", ", DriftedPaths.Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)));
        }
        return 0;
    }
}

internal static class RepositoryReconciliation
{
    internal static RepositoryChangePlan Plan(RepositoryState state, string profile, bool useSourceTool = false,
        string? conflictOutput = null, IReadOnlyDictionary<string, string>? resolutions = null)
    {
        var sourceTool = useSourceTool || state.Manifest?.ToolSource == "checkout";
        if (sourceTool && !File.Exists(RepositoryFiles.Resolve(state.Root, RepositoryBundle.ToolProjectPath)))
        {
            throw new InvalidDataException("Checkout Tool requires " + RepositoryBundle.ToolProjectPath + ".");
        }
        var currentTemplates = sourceTool ? RepositoryBundle.ManagedTemplates : RepositoryBundle.ManagedTemplates
            .Where(item => !RepositoryBundle.FrameworkManagedPaths.Contains(item.Key))
            .ToDictionary(item => item.Key, item => item.Value, StringComparer.Ordinal);
        var owned = state.Manifest?.Files.ToDictionary(file => file.Path, StringComparer.Ordinal) ??
            new Dictionary<string, OwnedFile>(StringComparer.Ordinal);
        CustomizationRules.ValidateCompanions(state.Root);
        var inputs = currentTemplates.Keys.Concat(owned.Keys)
            .Concat(owned.Values.Where(file => file.BasePath is not null).Select(file => file.BasePath!))
            .Concat(RepositoryBundle.CustomizablePaths.Select(CustomizationRules.BasePath))
            .Append(OwnershipManifestStore.ManifestPath).Distinct(StringComparer.Ordinal)
            .ToDictionary(path => RepositoryFiles.Resolve(state.Root, path),
                path => File.Exists(RepositoryFiles.Resolve(state.Root, path))
                    ? CustomizationRules.ReadText(RepositoryFiles.Resolve(state.Root, path)) : null, StringComparer.Ordinal);
        inputs[state.ManifestFile] = state.ManifestText;
        if (owned.Keys.Any(path => !RepositoryBundle.ManagedTemplates.ContainsKey(path) &&
            !RepositoryBundle.EditableScaffoldPaths.Contains(path, StringComparer.Ordinal) &&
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
            if (sourceTool && RepositoryBundle.FrameworkManagedPaths.Contains(path))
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
        var conflicts = new List<CustomizationConflict>();
        var usedResolutions = new HashSet<string>(StringComparer.Ordinal);
        var driftedPaths = new List<string>();
        foreach (var file in owned.Values.Where(file => file.BasePath is null))
        {
            var path = RepositoryFiles.Resolve(state.Root, file.Path);
            if (!File.Exists(path))
            {
                continue;
            }
            try
            {
                if (BundleCatalog.Hash(CustomizationRules.ReadText(path)) != file.Sha256)
                {
                    driftedPaths.Add(path);
                }
            }
            catch (InvalidDataException)
            {
                driftedPaths.Add(path);
            }
        }
        foreach (var (path, content) in currentTemplates)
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
            var result = content;
            if (RepositoryBundle.CustomizablePaths.Contains(path))
            {
                var basePath = RepositoryFiles.Resolve(state.Root, CustomizationRules.BasePath(path));
                var existing = owned.GetValueOrDefault(path);
                string? baseline = null;
                if (existing?.BasePath is not null)
                {
                    baseline = CustomizationRules.ReadText(basePath);
                    if (BundleCatalog.Hash(baseline) != existing.Sha256)
                    {
                        throw new InvalidDataException($"Customization base for '{path}' was modified.");
                    }
                    if (!File.Exists(destination))
                    {
                        throw new InvalidDataException($"Customizable target '{path}' was deleted; restore or explicitly reconcile it before updating.");
                    }
                }
                else if (File.Exists(basePath) || Directory.Exists(basePath))
                {
                    throw new InvalidDataException($"Unmanaged customization base at '{basePath}'.");
                }
                if (File.Exists(destination))
                {
                    var local = CustomizationRules.ReadText(destination);
                    if (baseline is null && existing is not null && BundleCatalog.Hash(local) != existing.Sha256)
                    {
                        if (existing.Sha256 != BundleCatalog.Hash(content))
                        {
                            throw new InvalidDataException($"Cannot recover the authentic old base for modified '{path}'. Restore its old upstream content before migration.");
                        }
                        baseline = content;
                    }
                    if (baseline is not null)
                    {
                        var merged = TemplateMerge.Merge(baseline, local, content);
                        if (merged is null)
                        {
                            var conflict = new CustomizationConflict(path, baseline, local, content);
                            merged = CustomizationConflicts.Resolve(conflict, resolutions);
                            if (merged is null)
                            {
                                conflicts.Add(conflict);
                            }
                            else
                            {
                                usedResolutions.Add(path);
                            }
                        }
                        result = merged ?? content;
                    }
                }
                CustomizationRules.Validate(path, result, content);
                if (!File.Exists(basePath) || baseline != content)
                {
                    changes.Add(new(basePath, content));
                }
            }
            if (!File.Exists(destination))
            {
                changes.Add(new(destination, result));
            }
            else
            {
                if (new FileInfo(destination).Length > 1024 * 1024)
                {
                    throw new InvalidDataException($"Managed file '{path}' is too large.");
                }
                if (CustomizationRules.ReadText(destination) != result)
                {
                    changes.Add(new(destination, result));
                }
            }
        }

        foreach (var file in owned.Values.Where(file => file.BasePath is not null &&
            !RepositoryBundle.CustomizablePaths.Contains(file.Path)))
        {
            var baseline = RepositoryFiles.Resolve(state.Root, file.BasePath!);
            if (BundleCatalog.Hash(CustomizationRules.ReadText(baseline)) != file.Sha256)
            {
                throw new InvalidDataException($"Customization base for '{file.Path}' was modified.");
            }
            if (RepositoryBundle.EditableScaffoldPaths.Contains(file.Path, StringComparer.Ordinal))
            {
                retiredFiles.Add(baseline);
                continue;
            }
            var target = RepositoryFiles.Resolve(state.Root, file.Path);
            if (File.Exists(target) && BundleCatalog.Hash(CustomizationRules.ReadText(target)) != file.Sha256)
            {
                throw new InvalidDataException($"Customized asset '{file.Path}' cannot be retired or made exact-managed; reconcile it first.");
            }
            retiredFiles.Add(baseline);
        }
        if (conflicts.Count != 0)
        {
            CustomizationConflicts.Fail(state.Root, conflicts, conflictOutput);
        }
        if (resolutions is not null && resolutions.Keys.Any(path => !usedResolutions.Contains(path)))
        {
            throw new InvalidDataException("Resolution supplied for a path without a current conflict.");
        }
        var manifest = new OwnershipManifest(3, RepositoryBundle.Version, currentTemplates
            .Where(item => !sourceTool || item.Key != RepositoryBundle.ToolManifestPath)
            .Select(item => new OwnedFile(item.Key, BundleCatalog.Hash(item.Value),
                RepositoryBundle.CustomizablePaths.Contains(item.Key) ? CustomizationRules.BasePath(item.Key) : null)).ToArray(),
            profile, RepositoryBundle.ToolVersion, sourceTool ? "checkout" : null);
        var text = OwnershipManifestStore.Serialize(manifest);
        return new(state.ManifestFile, text,
            !File.Exists(state.ManifestFile) || File.ReadAllText(state.ManifestFile) != text,
            changes, retiredFiles)
        { Inputs = inputs, DriftedPaths = driftedPaths };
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
