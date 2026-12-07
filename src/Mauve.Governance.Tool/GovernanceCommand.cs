using System.Text;
using Mauve.Cli.Declarations;
using Mauve.Cli.Definitions;
using Mauve.Cli.Invocation;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

[CliCommand("governance", IsRoot = true, Description = "Mauve.Governance repository policy and evidence tool.")]
[CliChild<RepoCommand>]
[CliChild<EvidenceCommand>]
[CliChild<MaintainerCommand>]
internal sealed partial class GovernanceCommand
{
}

[CliCommand("repo", Description = "Enroll, reconcile, validate, and diagnose a repository.")]
[CliChild<InitCommand>]
[CliChild<UpdateCommand>]
[CliChild<ValidateCommand>]
[CliChild<DoctorCommand>]
[CliChild<UpgradeCommand>]
internal sealed partial class RepoCommand
{
}

[CliCommand("evidence", Description = "Generate source traceability and import test-run evidence.")]
[CliChild<SourceCommand>]
[CliChild<TestEvidenceCommand>]
[CliChild<ValidationMatrixCommand>]
internal sealed partial class EvidenceCommand
{
}

[CliCommand("source", Description = "Work with source-only test traceability.")]
[CliChild<GenerateCommand>]
internal sealed partial class SourceCommand
{
}

[CliCommand("test", Description = "Work with observed test-run evidence.")]
[CliChild<ImportTestEvidenceCommand>]
internal sealed partial class TestEvidenceCommand
{
}

[CliCommand("maintainer", Description = "Prepare and verify Governance releases.")]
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

[CliOptionPack(Title = "C# parsing", Description = "Configure C# source parsing.")]
internal sealed partial class CSharpParseOptions
{
    [CliOption("language-version", Description = "Override the C# language version inferred from project files.")]
    public string? LanguageVersion { get; init; }

    [CliOption("define", Arity = OptionArity.RepeatedSingleCollection,
        Description = "Add a C# preprocessor symbol; may be supplied more than once.")]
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
