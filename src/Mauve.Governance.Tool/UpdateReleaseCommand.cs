using Mauve.Cli.Declarations;

namespace Mauve.Governance.Tool;

[CliCommand("upgrade", Description = "Check the trusted release and prepare an owned-file update.")]
internal sealed partial class UpgradeCommand
{
    [CliArgument("root", Description = "Enrolled Git repository to update from a trusted release.")]
    public string Root { get; init; } = "";

    [CliOption("from-running-tool", Description = "Apply and stage this already verified Tool without invoking the installed Tool.")]
    public bool FromRunningTool { get; init; }

    [CliHandler]
    internal int Run() => CommandErrors.Execute(() => ReleaseUpdater.Run(Root, FromRunningTool));
}
