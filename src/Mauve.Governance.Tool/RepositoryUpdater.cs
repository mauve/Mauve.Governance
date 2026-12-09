namespace Mauve.Governance.Tool;

internal sealed record RepositoryUpdateOptions(bool Check = false, bool UseSourceTool = false,
    string? ConflictOutput = null, IReadOnlyDictionary<string, string>? Resolutions = null);

internal static class RepositoryUpdater
{
    internal static int Run(string root, RepositoryUpdateOptions options)
    {
        var state = RepositoryState.OpenEnrolled(root);
        var profile = state.Manifest!.Profile ?? RepositoryProfiles.Core;
        if (options.Check && options.ConflictOutput is not null)
        {
            throw new InvalidDataException("--conflict-output requires --apply; --check is read-only.");
        }
        var plan = RepositoryReconciliation.Plan(state, profile, options.UseSourceTool, options.ConflictOutput, options.Resolutions);
        var scaffolds = RepositoryReconciliation.PlanScaffolds(state.Root);
        return plan.Reconcile(scaffolds, options.Check);
    }
}
