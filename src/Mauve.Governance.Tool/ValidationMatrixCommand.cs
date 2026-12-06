using Mauve.Cli.Declarations;
using Mauve.Cli.Definitions;
using Mauve.Governance.Requirements;
using Mauve.Governance.TestResults;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

[CliCommand("matrix", Description = "Generate a target-scoped validation evidence matrix.")]
internal sealed partial class ValidationMatrixCommand
{
    [CliArgument("root", Description = "Enrolled repository containing feature documents and validation targets.")]
    public string Root { get; init; } = "";

    [CliOption("automated", Arity = OptionArity.RepeatedSingleCollection,
        Description = "Target-aware automated evidence report; may be supplied more than once.")]
    public IReadOnlyList<string>? Automated { get; init; }

    [CliOption("manual", Arity = OptionArity.RepeatedSingleCollection,
        Description = "Versioned manual evidence JSON; may be supplied more than once.")]
    public IReadOnlyList<string>? Manual { get; init; }

    [CliOption("procedure", Arity = OptionArity.RepeatedSingleCollection,
        Description = "Automated procedure observations; may be supplied more than once.")]
    public IReadOnlyList<string>? Procedure { get; init; }

    [CliOption("output", IsRequired = true, Description = "Path for the versioned matrix JSON report.")]
    public string Output { get; init; } = "";

    [CliOption("verify", Description = "Fail if any configured target or applicable cell is not passed or waived.")]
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
        var traceability = TraceabilityGenerator.GenerateFromDirectory(state.Root);
        if (!traceability.IsValid)
        {
            var diagnostic = traceability.Diagnostics[0];
            throw new InvalidDataException(
                $"{diagnostic.Code}: {diagnostic.Path}:{diagnostic.Line}: {diagnostic.Message}");
        }
        RepositoryValidator.ValidateTestTargets(traceability, applicability, targetIds);
        var links = RepositoryValidator.SourceLinks(traceability, applicability, targetIds);
        var gaps = ValidationGaps.ReadForReport(state.Root, applicability, links);
        var automated = Automated ?? [];
        var manual = Manual ?? [];
        var procedures = Procedure ?? [];
        var output = UnlinkedPath(Output);
        var requirements = Path.Combine(state.Root, "docs", "Requirements");
        var inputs = automated.Concat(manual).Concat(procedures).Concat([
            state.ManifestFile,
            Path.Combine(state.Root, "docs", "validation-targets.md"),
            Path.Combine(state.Root, "docs", "validation-gaps.md")
        ]);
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
        if (inputs.Any(path => string.Equals(UnlinkedPath(path), output, comparison)))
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
            automated.Select(TrxEvidence.LoadReport), manual, traceability, procedures);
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

    private static string UnlinkedPath(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full)!;
        var current = root;
        foreach (var part in Path.GetRelativePath(root, full).Split(Path.DirectorySeparatorChar))
        {
            current = Path.Combine(current, part);
            if (new FileInfo(current).LinkTarget is not null ||
                (File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidDataException("Matrix input and output paths must not traverse links.");
            }
        }
        return full;
    }
}
