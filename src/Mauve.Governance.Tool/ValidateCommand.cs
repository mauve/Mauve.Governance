using Mauve.Cli.Declarations;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

[CliCommand("validate", Description = "Check managed-file integrity and selected policy.")]
internal sealed partial class ValidateCommand(CSharpParseOptions parseOptions)
{
    [CliArgument("root", Description = "Enrolled repository directory to validate.")]
    public string Root { get; init; } = "";

    [CliOption("strict-planned", Description = "Apply active-document checks to Planned documents.")]
    public bool StrictPlanned { get; init; }

    [CliHandler]
    internal int Run() =>
        CommandErrors.Execute(() => RepositorySetup.Run("validate", Root, check: false,
            strictPlanned: StrictPlanned, parseOptions: parseOptions.ToTraceabilityParseOptions()));
}
