using Mauve.Cli.Declarations;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

[CliCommand("validate", Description = "Check owned files and supported declarations for the selected profile.")]
internal sealed partial class ValidateCommand(CSharpParseOptions parseOptions)
{
    [CliArgument("root", Description = "Enrolled repository directory to validate.")]
    public string Root { get; init; } = "";

    [CliOption("strict-planned", Description = "Apply active-document checks to Planned documents.")]
    public bool StrictPlanned { get; init; }

    [CliHandler]
    internal int Run() =>
        CommandErrors.Execute(() => RepositoryValidator.Run(Root,
            new(StrictPlanned, parseOptions.ToTraceabilityParseOptions())));
}
