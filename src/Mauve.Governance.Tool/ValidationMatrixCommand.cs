using Mauve.Cli.Declarations;
using Mauve.Cli.Definitions;
using Mauve.Governance.Requirements;
using Mauve.Governance.TestResults;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

[CliCommand("matrix", Description = "Build a report of validation results for configured targets.")]
internal sealed partial class ValidationMatrixCommand(CSharpParseOptions parseOptions)
{
    [CliArgument("root", Description = "Enrolled repository with feature documents and validation targets.")]
    public string Root { get; init; } = "";

    [CliOption("automated", Arity = OptionArity.RepeatedSingleCollection,
        Description = "Automated TRX evidence report. Use this option more than once to add reports.")]
    public IReadOnlyList<string>? Automated { get; init; }

    [CliOption("manual", Arity = OptionArity.RepeatedSingleCollection,
        Description = "Manual evidence report. Use this option more than once to add reports.")]
    public IReadOnlyList<string>? Manual { get; init; }

    [CliOption("procedure", Arity = OptionArity.RepeatedSingleCollection,
        Description = "Automated procedure report. Use this option more than once to add reports.")]
    public IReadOnlyList<string>? Procedure { get; init; }

    [CliOption("output", IsRequired = true, Description = "Path for the versioned matrix JSON report.")]
    public string Output { get; init; } = "";

    [CliOption("verify", Description = "Fail unless all configured targets and applicable results are passed or validly waived.")]
    public bool Verify { get; init; }

    [CliHandler]
    internal int ExecuteCommand() =>
        string.IsNullOrWhiteSpace(Root) || string.IsNullOrWhiteSpace(Output)
            ? CommandErrors.Usage("A repository and --output are required.")
            : CommandErrors.Execute(Run);

    private int Run()
    {
        var state = RepositoryState.OpenEnrolled(Root);
        var targetIds = ValidationTargets.Load(state.Root).Select(target => target.Id)
            .ToHashSet(StringComparer.Ordinal);
        var applicability = Mauve.Governance.Requirements.RequirementDocuments.GetTargetApplicability(
            state.Root, targetIds);
        var requirementInventory =
            Mauve.Governance.Requirements.RequirementDocuments.GetRequirementInventory(state.Root);
        var featureSummaries =
            Mauve.Governance.Requirements.RequirementDocuments.SummarizeFeatures(state.Root);
        var traceability = TraceabilityGenerator.GenerateFromDirectory(state.Root,
            parseConfiguration: parseOptions.ToTraceabilityParseOptions());
        if (!traceability.IsValid)
        {
            var diagnostic = traceability.Diagnostics[0];
            throw new InvalidDataException(
                $"{diagnostic.Code}: {diagnostic.Path}:{diagnostic.Line}: {diagnostic.Message}");
        }
        if (featureSummaries.Active.Count + featureSummaries.Planned.Count != 0)
            RepositoryValidator.ValidateTestLinks(traceability, requirementInventory, featureSummaries);
        RepositoryValidator.ValidateTestTargets(traceability, applicability, targetIds, requirementInventory,
            featureSummaries);
        var links = RepositoryValidator.SourceLinks(traceability, applicability, targetIds, requirementInventory);
        var gaps = ValidationGaps.ReadForReport(state.Root, applicability, links);
        var automated = Automated ?? [];
        var manual = Manual ?? [];
        var procedures = Procedure ?? [];
        var output = RepositoryFiles.UnlinkedPath(Output);
        var requirements = Path.Combine(state.Root, "docs", "Requirements");
        var inputs = automated.Concat(manual).Concat(procedures).Concat([
            state.ManifestFile,
            Path.Combine(state.Root, "docs", "validation-targets.md"),
            Path.Combine(state.Root, "docs", "validation-gaps.md")
        ]);
        var procedurePaths = gaps.SelectMany(gap => gap.Method switch
        {
            ValidationMethod.Manual => new[] { ValidationMatrix.Procedure(gap.EvidenceOrProcedure) }
                .Where(path => AutomatedProcedures.IsProcedurePath(path, allowWhitespace: true)),
            ValidationMethod.PortableAutomated or ValidationMethod.EnvironmentGatedAutomated =>
                AutomatedProcedures.Paths(gap),
            _ => []
        });
        inputs = inputs.Concat(procedurePaths.Select(path => Path.Combine(state.Root, path)));
        if (Directory.Exists(requirements))
        {
            inputs = inputs.Concat(Directory.EnumerateFiles(requirements, "*.md"));
            var planned = Path.Combine(requirements, "Planned");
            if (Directory.Exists(planned))
            {
                inputs = inputs.Concat(Directory.EnumerateFiles(planned, "*.md"));
            }
        }
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (inputs.Any(path => string.Equals(RepositoryFiles.UnlinkedPath(path), output, comparison)))
        {
            throw new InvalidDataException("Matrix output cannot replace an input.");
        }
        var relativeOutput = Path.GetRelativePath(state.Root, output);
        if (!Path.IsPathRooted(relativeOutput) &&
            relativeOutput != ".." && !relativeOutput.StartsWith(".." + Path.DirectorySeparatorChar, comparison) &&
            new[] { ".cs", ".csproj", ".props", ".targets" }
                .Contains(Path.GetExtension(output), StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Matrix output cannot replace a source or project input.");
        }
        var report = ValidationMatrix.Build(applicability, targetIds, gaps,
            automated.Select(TrxEvidence.LoadReport), manual, traceability, procedures,
            requirementInventory.Count == 0 ? null : requirementInventory, featureSummaries);
        ValidationMatrix.Save(report, output);
        Console.WriteLine($"Generated {report.Cells.Length} target-scoped requirement cells " +
            $"(passed={report.Cells.Count(cell => cell.Status == "Passed")}, " +
            $"incomplete={report.Cells.Count(cell => cell.Status == "Incomplete")}, " +
            $"failed={report.Cells.Count(cell => cell.Status is "Failed" or "Mixed")}, " +
            $"unobserved={report.Cells.Count(cell => cell.Status == "NotObserved")}).");
        if (Verify)
        {
            var problems = ValidationMatrix.VerificationProblems(report, targetIds);
            if (problems.Length != 0)
            {
                var details = string.Join("; ", problems.Take(20));
                Console.Error.WriteLine($"MG-GOV-0002: Matrix verification failed ({problems.Length} issues): {details}.");
                return 1;
            }
            Console.WriteLine("Matrix verification succeeded (passed or waived).");
        }
        else
        {
            Console.WriteLine("Report-only mode; this report is not a release gate.");
        }
        return 0;
    }
}
