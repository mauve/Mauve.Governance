using Mauve.Cli.Declarations;

namespace Mauve.Governance.Tool;

[CliCommand("doctor", Description = "Report enforced and unavailable governance capabilities.")]
internal sealed partial class DoctorCommand(CSharpParseOptions parseOptions)
{
    [CliArgument("root", Description = "Enrolled repository directory to diagnose.")]
    public string Root { get; init; } = "";

    [CliHandler]
    internal int Run() => CommandErrors.Execute(() =>
    {
        Console.WriteLine("Governance capabilities: managed asset ownership, profile validation, source declarations, test metadata analysis and TRX evidence tools are available.");
        var selected = RepositorySetup.CurrentProfile(Root);
        Console.WriteLine($"Profile {selected}: managed-file integrity, present feature-document structure and active requirement/source declarations are enforced.");
        if (selected == "core-requirements")
        {
            Console.WriteLine("Feature lifecycle: docs/Requirements and Planned README files are required.");
        }
        Console.WriteLine("Test metadata: analyzer available, not a universal consumer gate.");
        Console.WriteLine("Source-only traceability: enforced by validate, not runner discovery or observed outcomes.");
        Console.WriteLine("Local-only adoption: install from a local package feed; consumer hosted validation and release updates require explicit opt-in and published packages.");
        Console.WriteLine("TRX evidence: parser and VSTest trait logger available for all four adapters; protected consumer provenance is not verified.");
        Console.WriteLine("Other policy modules, release publishing and protected CI evidence: not enforced.");
        return RepositorySetup.Run("validate", Root, check: false,
            parseOptions: parseOptions.ToTraceabilityParseOptions());
    });
}
