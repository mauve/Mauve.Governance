namespace Mauve.Governance.Tool;

internal static class RepositoryTransaction
{
    internal static void Apply(RepositoryChangePlan plan, IReadOnlyList<RepositoryChange> scaffolds)
    {
        CustomizationRules.ValidateCompanions(Path.GetDirectoryName(Path.GetDirectoryName(plan.ManifestFile))!);
        var writes = plan.ManagedChanges.Concat(scaffolds)
            .Concat(plan.ManifestChanged ? [new RepositoryChange(plan.ManifestFile, plan.ManifestText)] : []).ToArray();
        var expected = plan.Inputs.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        foreach (var scaffold in scaffolds)
        {
            expected.TryAdd(scaffold.Path, null);
        }
        foreach (var (path, content) in expected)
        {
            _ = RepositoryFiles.UnlinkedPath(path);
            if (Directory.Exists(path) || (File.Exists(path) ? CustomizationRules.ReadText(path) : null) != content)
            {
                throw new InvalidDataException($"Repository input changed during update planning: '{path}'. Retry the update.");
            }
        }
        var applied = new List<string>();
        try
        {
            foreach (var change in writes)
            {
                RepositoryFiles.WriteAtomic(change.Path, change.Content);
                applied.Add(change.Path);
            }
            foreach (var path in plan.RetiredFiles)
            {
                File.Delete(path);
                applied.Add(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            var failures = new List<Exception> { exception };
            foreach (var path in applied.AsEnumerable().Reverse())
            {
                try
                {
                    if (expected[path] is { } content)
                    {
                        RepositoryFiles.WriteAtomic(path, content);
                    }
                    else
                    {
                        File.Delete(path);
                    }
                }
                catch (Exception rollback) when (rollback is IOException or UnauthorizedAccessException)
                {
                    failures.Add(rollback);
                }
            }
            throw new IOException(failures.Count == 1
                ? "Governance update failed; file contents were rolled back."
                : "Governance update and rollback failed; inspect repository state before retrying.",
                new AggregateException(failures));
        }
    }
}
