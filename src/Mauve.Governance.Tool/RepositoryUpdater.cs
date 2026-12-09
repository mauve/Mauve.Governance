namespace Mauve.Governance.Tool;

internal sealed record RepositoryUpdateOptions(bool Check = false, bool UseSourceTool = false);

internal static class RepositoryUpdater
{
    internal static int Run(string root, RepositoryUpdateOptions options)
    {
        var state = RepositoryState.OpenEnrolled(root);
        var profile = state.Manifest!.Profile ?? RepositoryProfiles.Core;
        var plan = RepositoryReconciliation.Plan(state, profile, options.UseSourceTool);
        var scaffolds = RepositoryReconciliation.PlanScaffolds(state.Root);
        return plan.Reconcile(scaffolds, options.Check);
    }
}
