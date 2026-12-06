using Mauve.Governance.Requirements;

namespace Mauve.Governance.Tool;

internal sealed record RepositoryInitializationOptions(string? Profile = null, string? BundleVersion = null,
    bool Check = false);

internal static class RepositoryInitializer
{
    internal static int Run(string root, RepositoryInitializationOptions options)
    {
        if (options.Profile is null || options.BundleVersion is null)
        {
            throw new InvalidDataException("Enrollment requires an explicit --profile and --bundle-version.");
        }
        if (!OwnershipManifestStore.SupportedProfile(options.Profile))
        {
            throw new InvalidDataException($"Unsupported Governance profile '{options.Profile}'.");
        }
        if (options.BundleVersion != RepositoryBundle.Version)
        {
            throw new InvalidDataException($"Unsupported Governance bundle version '{options.BundleVersion}'.");
        }
        var state = RepositoryState.Open(root);
        if (state.Manifest is not null)
        {
            throw new InvalidDataException("Repository is already enrolled; use update.");
        }
        var targets = RepositoryFiles.Resolve(state.Root, "docs/validation-targets.md");
        if (File.Exists(targets))
        {
            _ = ValidationTargets.Load(state.Root);
        }
        if (options.Profile == RepositoryProfiles.Requirements)
        {
            var requirements = Path.Combine(state.Root, "docs", "Requirements");
            var complete = File.Exists(Path.Combine(requirements, "README.md")) &&
                File.Exists(Path.Combine(requirements, "Planned", "README.md"));
            if (complete)
            {
                RequirementDocuments.Validate(state.Root);
            }
            else if (Directory.Exists(requirements) &&
                Directory.EnumerateFiles(requirements, "FEAT-*.md", SearchOption.AllDirectories).Any())
            {
                throw new InvalidDataException("Feature documents exist without both lifecycle README files; add them before enrolling core-requirements.");
            }
        }
        var plan = RepositoryReconciliation.Plan(state, options.Profile);
        var scaffolds = RepositoryReconciliation.PlanScaffolds(state.Root);
        return plan.Reconcile(scaffolds, options.Check);
    }
}
