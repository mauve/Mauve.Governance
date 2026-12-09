using System.Text.Json;
using System.Text.Json.Serialization;
using Mauve.Governance.Templates;

namespace Mauve.Governance.Tool;

internal sealed record CustomizationConflict(string Path, string Base, string Local, string Upstream)
{
    internal string Fingerprint => BundleCatalog.Hash(
        JsonSerializer.Serialize(new[] { Path, Base, Local, Upstream }, ConflictJsonContext.Default.StringArray));
}

[JsonSerializable(typeof(string[]))]
internal sealed partial class ConflictJsonContext : JsonSerializerContext;

internal static class CustomizationConflicts
{
    internal static string? Resolve(CustomizationConflict conflict, IReadOnlyDictionary<string, string>? resolutions)
    {
        if (resolutions is null || !resolutions.TryGetValue(conflict.Path, out var file))
        {
            return null;
        }
        var full = RepositoryFiles.UnlinkedPath(file);
        var binding = RepositoryFiles.UnlinkedPath(Path.Combine(Path.GetDirectoryName(full)!, "inputs.sha256"));
        if (CustomizationRules.ReadText(binding).Trim() != conflict.Fingerprint)
        {
            throw new InvalidDataException("Resolution does not match the current base/local/upstream inputs: " + conflict.Path);
        }
        return CustomizationRules.ReadText(full);
    }

    internal static void Fail(string root, IReadOnlyList<CustomizationConflict> conflicts, string? output)
    {
        root = RepositoryFiles.UnlinkedPath(root);
        if (output is not null)
        {
            var directory = RepositoryFiles.UnlinkedPath(output);
            var relative = Path.GetRelativePath(root, directory);
            var outside = Path.IsPathRooted(relative) || relative == ".." ||
                relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
            if (!outside ||
                Directory.Exists(directory) || File.Exists(directory))
            {
                throw new InvalidDataException("Conflict output must be a new directory outside the enrolled repository.");
            }
            Directory.CreateDirectory(directory);
            foreach (var conflict in conflicts)
            {
                var target = Path.Combine(directory, conflict.Fingerprint);
                Directory.CreateDirectory(target);
                RepositoryFiles.WriteAtomic(Path.Combine(target, "path.json"),
                    JsonSerializer.Serialize(new[] { conflict.Path }, ConflictJsonContext.Default.StringArray) + "\n");
                RepositoryFiles.WriteAtomic(Path.Combine(target, "base.txt"), conflict.Base);
                RepositoryFiles.WriteAtomic(Path.Combine(target, "local.txt"), conflict.Local);
                RepositoryFiles.WriteAtomic(Path.Combine(target, "upstream.txt"), conflict.Upstream);
                RepositoryFiles.WriteAtomic(Path.Combine(target, "inputs.sha256"), conflict.Fingerprint + "\n");
            }
            RepositoryFiles.WriteAtomic(Path.Combine(directory, "conflicts.json"),
                JsonSerializer.Serialize(conflicts.Select(conflict => conflict.Fingerprint).ToArray(),
                    ConflictJsonContext.Default.StringArray) + "\n");
        }
        throw new InvalidDataException("Customization conflict; no repository files changed: " +
            string.Join(", ", conflicts.Select(conflict => conflict.Path)) +
            ". Export with --conflict-output; review the inputs and supply --resolution path=resolved-file.");
    }
}
