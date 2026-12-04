using Mauve.Cli.Declarations;
using Mauve.Cli.Definitions;
using Mauve.Governance.TestResults;

namespace Mauve.Governance.Tool;

[CliCommand("import", Description = "Import TRX run evidence into a versioned report.")]
internal sealed partial class ImportTestEvidenceCommand
{
    [CliArgument("trx", MinimumValues = 1, MaximumValues = -1,
        Description = "One or more metadata-bearing TRX run files to import.")]
    public required IReadOnlyList<string> TrxFiles { get; init; }

    [CliOption("input", Description = "Existing evidence report to extend.")]
    public string? InputReport { get; init; }

    [CliOption("output", IsRequired = true, Description = "Path for the versioned JSON evidence report.")]
    public string Output { get; init; } = "";

    [CliHandler]
    internal int ExecuteCommand() =>
        TrxFiles.Any(string.IsNullOrWhiteSpace) || string.IsNullOrWhiteSpace(Output)
            ? CommandErrors.Usage("At least one TRX file and --output are required.")
            : CommandErrors.Execute(() => Run([.. TrxFiles], InputReport, Output));

    private static int Run(string[] files, string? input, string output)
    {
        if (files.Any(file => string.Equals(Path.GetFullPath(file), Path.GetFullPath(output), StringComparison.Ordinal)))
        {
            return CommandErrors.Usage("Report output cannot replace a TRX input.");
        }
        var report = input is null ? TrxEvidence.Empty : TrxEvidence.LoadReport(input);
        foreach (var file in files)
        {
            report = TrxEvidence.AddTrx(report, file);
        }
        TrxEvidence.Save(report, output);
        Console.WriteLine($"Imported {report.Runs.Length} distinct TRX runs; {report.Features.Length} features:");
        foreach (var feature in report.Features)
        {
            Console.WriteLine($"{feature.Id}: {feature.Status} (pass={feature.Passed}, fail={feature.Failed}, other={feature.Other}, skipped={feature.Skipped})");
        }
        return 0;
    }
}
