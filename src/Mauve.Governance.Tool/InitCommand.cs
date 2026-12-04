using Mauve.Cli.Declarations;

namespace Mauve.Governance.Tool;

[CliCommand("init", Description = "Enroll a repository in the selected governance profile.")]
internal sealed partial class InitCommand
{
    [CliArgument("root", Description = "Repository directory to enroll.")]
    public string Root { get; init; } = "";

    [CliOption("profile", IsRequired = true, Description = "Policy profile: core or core-requirements.")]
    public string Profile { get; init; } = "";

    [CliOption("bundle-version", IsRequired = true, Description = "Exact current governance bundle version to install.")]
    public string BundleVersion { get; init; } = "";

    [CliOption("check", Description = "Preview enrollment without writing files.")]
    public bool Check { get; init; }

    [CliHandler]
    internal int Run() =>
        string.IsNullOrWhiteSpace(Root) || string.IsNullOrWhiteSpace(Profile) ||
        BundleVersion != RepositorySetup.CurrentBundleVersion
            ? CommandErrors.Usage("Specify a repository, profile and the current --bundle-version.")
            : CommandErrors.Execute(() => RepositorySetup.Run("init", Root, Check, Profile, BundleVersion));
}
