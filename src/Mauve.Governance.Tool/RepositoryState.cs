namespace Mauve.Governance.Tool;

internal sealed record RepositoryState(string Root, string ManifestFile, OwnershipManifest? Manifest)
{
    internal string? ManifestText { get; init; }

    internal static RepositoryState Open(string root)
    {
        var fullRoot = RepositoryFiles.UnlinkedPath(root);
        if (!Directory.Exists(fullRoot))
        {
            throw new DirectoryNotFoundException($"Repository root does not exist: '{fullRoot}'.");
        }
        var manifestFile = RepositoryFiles.Resolve(fullRoot, OwnershipManifestStore.ManifestPath);
        var text = File.Exists(manifestFile) ? CustomizationRules.ReadText(manifestFile) : null;
        var manifest = text is null ? null : OwnershipManifestStore.Parse(text);
        if (manifest is not null)
        {
            RepositoryBundle.ValidateOwnership(manifest);
        }
        return new(fullRoot, manifestFile, manifest) { ManifestText = text };
    }

    internal static RepositoryState OpenEnrolled(string root)
    {
        var state = Open(root);
        if (state.Manifest is null)
        {
            throw new InvalidDataException("Repository has no ownership manifest; use init for explicit enrollment.");
        }
        return state;
    }
}
