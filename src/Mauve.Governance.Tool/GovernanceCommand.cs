using System.Text;
using Mauve.Cli.Declarations;
using Mauve.Cli.Definitions;
using Mauve.Cli.Invocation;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

[CliCommand("governance", IsRoot = true, Description = "Install repository governance files and work with validation evidence.")]
[CliChild<RepoCommand>]
[CliChild<EvidenceCommand>]
[CliChild<MaintainerCommand>]
[CliChild<VersionCommand>]
internal sealed partial class GovernanceCommand
{
    [CliOption("version", Description = "Print the Governance Tool package version.")]
    public bool Version { get; init; }

    [CliHandler]
    internal int ExecuteCommand()
    {
        if (!Version)
        {
            return CommandErrors.Usage("The selected command has no handler.");
        }

        Console.WriteLine(RepositoryBundle.ToolVersion);
        return 0;
    }
}

[CliCommand("repo", Description = "Enroll a repository, update its owned files, and run available checks.")]
[CliChild<InitCommand>]
[CliChild<UpdateCommand>]
[CliChild<ValidateCommand>]
[CliChild<DoctorCommand>]
[CliChild<UpgradeCommand>]
internal sealed partial class RepoCommand
{
}

[CliCommand("evidence", Description = "Review test links and import outcomes reported by test runners.")]
[CliChild<SourceCommand>]
[CliChild<TestEvidenceCommand>]
[CliChild<ValidationMatrixCommand>]
internal sealed partial class EvidenceCommand
{
}

[CliCommand("source", Description = "Index test links declared in source files; this does not run tests.")]
[CliChild<GenerateCommand>]
[CliChild<SourceDiffCommand>]
internal sealed partial class SourceCommand
{
}

[CliCommand("test", Description = "Import outcomes reported by test runners.")]
[CliChild<ImportTestEvidenceCommand>]
internal sealed partial class TestEvidenceCommand
{
}

[CliCommand("maintainer", Description = "Prepare and check Governance package releases.")]
[CliChild<ReleaseCommand>]
[CliChild<PackagesCommand>]
internal sealed partial class MaintainerCommand
{
}

[CliCommand("release", Description = "Prepare release notes and package evidence.")]
[CliChild<ReleaseNotesCommand>]
[CliChild<ReleaseEvidenceCommand>]
internal sealed partial class ReleaseCommand
{
}

[CliCommand("packages", Description = "Verify packaged Governance artifacts.")]
[CliChild<VerifyPackagesCommand>]
internal sealed partial class PackagesCommand
{
}

[CliOptionPack(Title = "C# source options", Description = "Set how C# source files are parsed.")]
internal sealed partial class CSharpParseOptions
{
    [CliOption("language-version", Description = "Use this C# language version instead of the project setting.")]
    public string? LanguageVersion { get; init; }

    [CliOption("define", Arity = OptionArity.RepeatedSingleCollection,
        Description = "Add a C# preprocessor symbol. Use this option more than once to add multiple symbols.")]
    public IReadOnlyList<string>? Defines { get; init; }

    internal TraceabilityParseOptions ToTraceabilityParseOptions() =>
        new(LanguageVersion, Defines ?? []);
}

internal sealed class GovernanceDiagnosticWriter(TextWriter writer) : TextWriter
{
    private readonly TextWriter _writer = writer;

    public override Encoding Encoding => _writer.Encoding;

    public override void WriteLine(string? value) =>
        _writer.WriteLine(value?.StartsWith("MG-GOV-", StringComparison.Ordinal) == true
            ? value
            : $"MG-GOV-0001: {value}");
}

internal static class GovernanceCli
{
    internal static CliHostOptions CreateHostOptions() =>
        new CliHostOptionsBuilder()
            .WithStandardError(new GovernanceDiagnosticWriter(Console.Error))
            .WithExitCodes(invalidInput: 2, noHandler: 2)
            .Build();
}
