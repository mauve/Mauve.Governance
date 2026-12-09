using Mauve.Governance.Requirements;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

internal sealed record RepositoryValidationOptions(bool StrictPlanned = false,
    TraceabilityParseOptions? ParseOptions = null);

internal static class RepositoryValidator
{
    internal static int Run(string root, RepositoryValidationOptions? options = null)
    {
        options ??= new();
        var state = RepositoryState.OpenEnrolled(root);
        var profile = state.Manifest!.Profile ?? RepositoryProfiles.Core;
        var plan = RepositoryReconciliation.Plan(state, profile);
        if (plan.HasChanges)
        {
            var changedPaths = plan.ManagedChanges.Select(change => change.Path)
                .Concat(plan.RetiredFiles)
                .Concat(plan.ManifestChanged ? [plan.ManifestFile] : [])
                .Select(path => Path.GetRelativePath(state.Root, path).Replace('\\', '/'))
                .Order(StringComparer.Ordinal);
            throw new InvalidDataException(
                "Managed Governance files differ from the ownership manifest or bundle: " +
                string.Join(", ", changedPaths) + ".");
        }
        if (profile == RepositoryProfiles.Requirements &&
            !Directory.Exists(Path.Combine(state.Root, "docs", "Requirements")))
        {
            throw new InvalidDataException("Profile core-requirements requires docs/Requirements and its Planned lifecycle.");
        }
        if (!File.Exists(RepositoryFiles.Resolve(state.Root, "docs/AGENT_INSTRUCTIONS.md")))
        {
            throw new InvalidDataException("Repository-owned docs/AGENT_INSTRUCTIONS.md is missing; run update to scaffold it.");
        }
        var targets = ValidationTargets.Load(state.Root);
        RequirementDocuments.Validate(state.Root, options.StrictPlanned);
        var applicability = Mauve.Governance.Requirements.RequirementDocuments.GetTargetApplicability(
            state.Root, targets.Select(target => target.Id),
            options.StrictPlanned);
        var featureSummaries = RequirementDocuments.SummarizeFeatures(state.Root, options.StrictPlanned);
        var traceability = TraceabilityGenerator.GenerateFromDirectory(state.Root,
            parseConfiguration: options.ParseOptions);
        if (!traceability.IsValid)
        {
            var diagnostic = traceability.Diagnostics[0];
            throw new InvalidDataException(
                $"{diagnostic.Code}: {diagnostic.Path}:{diagnostic.Line}: {diagnostic.Message}");
        }
        var targetIds = targets.Select(target => target.Id).ToHashSet(StringComparer.Ordinal);
        ValidateTestTargets(traceability, applicability, targetIds);
        var sourceLinks = SourceLinks(traceability, applicability, targetIds);
        var gaps = ValidationGaps.Validate(state.Root, applicability, sourceLinks);
        WriteReport(state, featureSummaries, targets, applicability, gaps, options.StrictPlanned);
        return 0;
    }

    private static void WriteReport(RepositoryState state, RequirementFeatureSummaries featureSummaries,
        IReadOnlyList<ValidationTarget> targets, TargetApplicability applicability,
        IReadOnlyList<ValidationGap> gaps, bool strictPlanned)
    {
        Console.WriteLine("Managed Governance files: valid");
        Console.WriteLine($"  Template version: {state.Manifest!.BundleVersion}");
        var customized = state.Manifest.Files.Count(file => file.BasePath is not null &&
            Mauve.Governance.Templates.BundleCatalog.Hash(
                CustomizationRules.ReadText(RepositoryFiles.Resolve(state.Root, file.Path))) != file.Sha256);
        Console.WriteLine($"  Locally customized targets: {customized}; base integrity and known structural invariants checked.");
        Console.WriteLine("  Customization checks do not prove semantic policy or full compiler-configuration compliance.");

        Console.WriteLine("Active Features: valid");
        WriteFeatures(featureSummaries.Active);

        Console.WriteLine("Planned Features: valid");
        WriteFeatures(featureSummaries.Planned);
        Console.WriteLine(strictPlanned
            ? "  Strict planned-document checks were applied; planned work is not evidence."
            : "  Lifecycle checks only; planned work is not evidence.");

        Console.WriteLine("Validation targets: valid");
        foreach (var target in targets)
        {
            var usage = applicability.Requirements.Values.Count(requirementTargets =>
                requirementTargets.Contains(target.Id));
            Console.WriteLine(usage == 0
                ? $"  Target {target.Id}: no usage"
                : $"  Target {target.Id}: {usage} requirements");
        }

        Console.WriteLine("Validation gaps: valid");
        foreach (var method in new[]
        {
            ValidationMethod.Waived,
            ValidationMethod.PortableAutomated,
            ValidationMethod.EnvironmentGatedAutomated,
            ValidationMethod.Manual,
            ValidationMethod.Missing
        })
        {
            var count = gaps.Count(gap => gap.Method == method);
            if (count != 0)
            {
                Console.WriteLine($"  {ValidationMethodLabel(method)}: {count}");
            }
        }
        Console.WriteLine("  Method counts are declarations, not test-run evidence.");
    }

    private static void WriteFeatures(IReadOnlyList<FeatureRequirementSummary> features)
    {
        if (features.Count == 0)
        {
            Console.WriteLine("  none");
            return;
        }

        foreach (var feature in features)
        {
            Console.WriteLine($"  {feature.FeatureId}: valid, {feature.Requirements} requirements");
        }
    }

    private static string ValidationMethodLabel(ValidationMethod method) => method switch
    {
        ValidationMethod.Waived => "Waived",
        ValidationMethod.PortableAutomated => "Portable automated",
        ValidationMethod.EnvironmentGatedAutomated => "Environment-gated automated",
        ValidationMethod.Manual => "Manual",
        ValidationMethod.Missing => "Missing",
        _ => throw new ArgumentOutOfRangeException(nameof(method))
    };

    internal static void ValidateTestTargets(TraceabilityReport traceability, TargetApplicability applicability,
        IReadOnlySet<string> targetIds)
    {
        foreach (var test in traceability.Tests.Where(test => test.ValidationTargets.Count != 0))
        {
            if (test.ValidationTargets.Any(target => !targetIds.Contains(target)) ||
                applicability.Features.Count != 0 &&
                (test.Feature is null || !applicability.Features.TryGetValue(test.Feature, out var applicable) ||
                 test.ValidationTargets.Any(target => !applicable.Contains(target))))
            {
                throw new InvalidDataException($"Test {test.Id} has unknown or inapplicable validation targets.");
            }
        }
    }

    internal static IEnumerable<(string RequirementId, string Target)> SourceLinks(
        TraceabilityReport traceability, TargetApplicability applicability, IReadOnlySet<string> targetIds) =>
        traceability.Tests.SelectMany(test =>
        {
            var applicable = test.Feature is not null && applicability.Features.TryGetValue(test.Feature, out var featureTargets)
                ? featureTargets : targetIds;
            IEnumerable<string> testTargets = test.ValidationTargets.Count == 0 ? applicable : test.ValidationTargets;
            return test.Requirements.SelectMany(requirement => testTargets.Select(target => (requirement, target)));
        });
}
