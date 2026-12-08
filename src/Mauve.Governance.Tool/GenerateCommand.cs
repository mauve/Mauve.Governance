using Mauve.Cli.Declarations;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

[CliCommand("generate", Description = "Produce source-only test traceability.")]
internal sealed partial class GenerateCommand(CSharpParseOptions parseOptions)
{
    [CliArgument("root", Description = "Source directory to scan for test metadata.")]
    public string Root { get; init; } = "";

    [CliArgument("output", Description = "Path to the generated source-only JSON index.")]
    public string Output { get; init; } = "";

    [CliOption("check", Description = "Compare with the existing index without writing.")]
    public bool Check { get; init; }

    [CliHandler]
    internal int ExecuteCommand() =>
        string.IsNullOrWhiteSpace(Root) || string.IsNullOrWhiteSpace(Output) ||
        string.Equals(Path.GetExtension(Output), ".cs", StringComparison.OrdinalIgnoreCase)
            ? CommandErrors.Usage("Require a source root and JSON output path, not a C# source file.")
            : CommandErrors.Execute(() => Run(Root, Output, Check, parseOptions.ToTraceabilityParseOptions()));

    private static int Run(string root, string outputFile, bool check, TraceabilityParseOptions parseOptions)
    {
        var report = TraceabilityGenerator.GenerateFromDirectory(root, parseConfiguration: parseOptions);
        foreach (var diagnostic in report.Diagnostics)
        {
            Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.Path}:{diagnostic.Line}: {diagnostic.Message}");
        }
        if (!report.IsValid)
        {
            return 1;
        }
        var json = report.ToJson();
        if (check)
        {
            if (!File.Exists(outputFile) || new FileInfo(outputFile).Length > 64 * 1024 * 1024 ||
                File.ReadAllText(outputFile) != json)
            {
                Console.Error.WriteLine("MG-GOV-0002: Source-only traceability output is missing or stale.");
                return 1;
            }
        }
        else
        {
            var path = Path.GetFullPath(outputFile);
            var directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, $".governance-trace-{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(temporary, json);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }
        Console.WriteLine("## Source-only test declarations");
        Console.WriteLine();
        Console.WriteLine("Counts are declared test methods, not test-run evidence. " +
            "Only features and requirements referenced by these methods are listed.");
        foreach (var feature in report.Features)
        {
            Console.WriteLine();
            Console.WriteLine($"### {feature.Id}: {TestCount(feature.Tests.Count)}");
            Console.WriteLine();
            if (feature.Requirements.Count == 0)
            {
                Console.WriteLine("No requirements declared.");
            }
            foreach (var requirement in feature.Requirements)
            {
                Console.WriteLine($"- {requirement.Id}: {TestCount(requirement.Tests.Count)}");
            }
        }
        Console.WriteLine();
        Console.WriteLine($"**Summary:** Source-only traceability: {report.Tests.Count} tests, {report.Features.Count} features. Not run evidence.");
        return 0;
    }

    private static string TestCount(int count) => $"{count} {(count == 1 ? "test" : "tests")}";
}
