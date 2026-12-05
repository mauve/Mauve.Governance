namespace Mauve.Governance.Tool;

internal sealed record RepositoryState(string Root, string ManifestFile, OwnershipManifest? Manifest)
{
    internal static RepositoryState Open(string root)
    {
        var fullRoot = Path.GetFullPath(root);
        if (!Directory.Exists(fullRoot))
        {
            throw new DirectoryNotFoundException($"Repository root does not exist: '{fullRoot}'.");
        }
        var manifestFile = RepositoryFiles.Resolve(fullRoot, OwnershipManifestStore.ManifestPath);
        var manifest = File.Exists(manifestFile) ? OwnershipManifestStore.Load(manifestFile) : null;
        if (manifest is not null)
        {
            RepositoryBundle.ValidateOwnership(manifest);
        }
        return new(fullRoot, manifestFile, manifest);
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
