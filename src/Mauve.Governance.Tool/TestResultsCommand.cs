using Mauve.Cli.Declarations;
using Mauve.Cli.Definitions;
using Mauve.Governance.TestResults;
using Mauve.Governance.Requirements;

namespace Mauve.Governance.Tool;

[CliCommand("import", Description = "Import TRX run evidence into a versioned report.")]
internal sealed partial class ImportTestEvidenceCommand
{
    [CliArgument("trx", MinimumValues = 1, MaximumValues = -1,
        Description = "One or more metadata-bearing TRX run files to import.")]
    public required IReadOnlyList<string> TrxFiles { get; init; }

    [CliOption("input", Description = "Existing evidence report to extend.")]
    public string? InputReport { get; init; }

    [CliOption("validation-target", IsRequired = true,
        Description = "Configured target where every supplied TRX file was run.")]
    public string ValidationTarget { get; init; } = "";

    [CliOption("root", Description = "Enrolled repository containing the validation target catalog (default: current directory).")]
    public string Root { get; init; } = ".";

    [CliOption("output", IsRequired = true, Description = "Path for the versioned JSON evidence report.")]
    public string Output { get; init; } = "";

    [CliHandler]
    internal int ExecuteCommand() =>
        TrxFiles.Any(string.IsNullOrWhiteSpace) || string.IsNullOrWhiteSpace(Output) ||
        string.IsNullOrWhiteSpace(ValidationTarget) || string.IsNullOrWhiteSpace(Root)
            ? CommandErrors.Usage("At least one TRX file, --validation-target and --output are required.")
            : CommandErrors.Execute(() => Run([.. TrxFiles], InputReport, Output, Root, ValidationTarget));

    private static int Run(string[] files, string? input, string output, string root, string validationTarget)
    {
        var state = RepositoryState.OpenEnrolled(root);
        var outputPath = RepositoryFiles.UnlinkedPath(output);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var protectedInputs = files.Concat([
            state.ManifestFile,
            Path.Combine(state.Root, "docs", "validation-targets.md")
        ]);
        if (protectedInputs.Any(file => string.Equals(RepositoryFiles.UnlinkedPath(file), outputPath, comparison)))
        {
            return CommandErrors.Usage("Report output cannot replace a TRX or repository input.");
        }
        if (input is not null) RepositoryFiles.UnlinkedPath(input);
        var targetIds = ValidationTargets.Load(state.Root).Select(target => target.Id)
            .ToHashSet(StringComparer.Ordinal);
        var requirementInventory =
            Mauve.Governance.Requirements.RequirementDocuments.GetRequirementInventory(state.Root);
        var featureSummaries =
            Mauve.Governance.Requirements.RequirementDocuments.SummarizeFeatures(state.Root);
        if (!targetIds.Contains(validationTarget))
        {
            throw new InvalidDataException($"Unknown validation target '{validationTarget}'.");
        }
        var report = input is null ? TrxEvidence.EmptyIdentified : TrxEvidence.LoadReport(input);
        if (report.SchemaVersion != 3 || report.Runs.Any(run => !targetIds.Contains(run.ValidationTarget!)))
        {
            throw new InvalidDataException(
                "Target-aware import requires schema-3 evidence; reimport " +
                "runner-generated TRX with test details and governance metadata.");
        }
        foreach (var file in files)
        {
            report = TrxEvidence.AddIdentifiedTrx(report, file, validationTarget);
        }
        var knownFeatures = featureSummaries.Active.Concat(featureSummaries.Planned)
            .Select(definition => definition.FeatureId)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var test in featureSummaries.Active.Count + featureSummaries.Planned.Count == 0
                     ? []
                     : report.Runs.SelectMany(run => run.Tests))
        {
            var features = test.Features ?? [test.Feature];
            if (features.Any(feature => !knownFeatures.Contains(feature)))
            {
                var invalid = features.First(feature => !knownFeatures.Contains(feature));
                throw new InvalidDataException(
                    $"TRX test '{test.Name}' refers to unknown feature '{invalid}'.");
            }
            var requirementLinks = test.RequirementLinks ??
                test.Requirements.Select(requirement => new EvidenceRequirementLink(test.Feature, requirement)).ToArray();
            foreach (var link in requirementLinks)
            {
                if (!requirementInventory.TryGetValue(link.Requirement, out var definition))
                {
                    throw new InvalidDataException(
                        $"TRX test '{test.Name}' refers to unknown requirement '{link.Requirement}'.");
                }
                if (definition.FeatureId != link.Feature)
                {
                    throw new InvalidDataException(
                        $"TRX test '{test.Name}' links requirement '{link.Requirement}' to '{link.Feature}', " +
                        $"but the requirement is owned by '{definition.FeatureId}'.");
                }
            }
        }
        if (report.Runs.SelectMany(run => run.Tests).SelectMany(test => test.ValidationTargets!)
            .Any(target => !targetIds.Contains(target)))
        {
            throw new InvalidDataException("TRX contains an unknown test validation target.");
        }
        TrxEvidence.Save(report, outputPath);
        Console.WriteLine($"Imported {report.Runs.Length} distinct TRX runs; {report.Features.Length} features:");
        foreach (var feature in report.Features)
        {
            Console.WriteLine($"{feature.Id} [{feature.ValidationTarget}]: {feature.Status} (pass={feature.Passed}, fail={feature.Failed}, other={feature.Other}, skipped={feature.Skipped})");
        }
        return 0;
    }
}
