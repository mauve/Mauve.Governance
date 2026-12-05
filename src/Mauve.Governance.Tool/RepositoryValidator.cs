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
        RequirementDocuments.Validate(state.Root, options.StrictPlanned);
        var summary = RequirementDocuments.Summarize(state.Root, options.StrictPlanned);
        var traceability = TraceabilityGenerator.GenerateFromDirectory(state.Root,
            parseConfiguration: options.ParseOptions);
        if (!traceability.IsValid)
        {
            var diagnostic = traceability.Diagnostics[0];
            throw new InvalidDataException(
                $"{diagnostic.Code}: {diagnostic.Path}:{diagnostic.Line}: {diagnostic.Message}");
        }
        ValidationGaps.Validate(state.Root, traceability.Tests.SelectMany(test => test.Requirements));
        Console.WriteLine($"Managed Governance files, active requirement methods and source declarations are valid ({traceability.Tests.Count} tests). Planned work, not evidence: {summary.PlannedDocuments} documents, {summary.PlannedRequirements} requirements; active: {summary.ActiveDocuments} documents, {summary.ActiveRequirements} requirements.");
        return 0;
    }
}
