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
            throw new InvalidDataException("Managed Governance files differ from the ownership manifest or bundle.");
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
        var summary = RequirementDocuments.Summarize(state.Root, options.StrictPlanned);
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
        ValidationGaps.Validate(state.Root, applicability, sourceLinks);
        Console.WriteLine($"Managed Governance files, active requirement methods and source declarations are valid ({traceability.Tests.Count} tests). Planned work, not evidence: {summary.PlannedDocuments} documents, {summary.PlannedRequirements} requirements; active: {summary.ActiveDocuments} documents, {summary.ActiveRequirements} requirements.");
        return 0;
    }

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
