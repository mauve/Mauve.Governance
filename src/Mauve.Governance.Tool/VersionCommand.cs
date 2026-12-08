using Mauve.Cli.Declarations;

namespace Mauve.Governance.Tool;

[CliCommand("version", Description = "Report the Tool version and optionally require a compatible version.")]
internal sealed partial class VersionCommand
{
    [CliOption("require", Description = "Require comma-separated version comparisons, such as >=0.19.0,!0.20.0.")]
    public string? Requirement { get; init; }

    [CliHandler]
    internal int ExecuteCommand()
    {
        var current = System.Version.Parse(RepositoryBundle.ToolVersion);
        if (Requirement is not null)
        {
            if (!VersionRequirement.TryParse(Requirement, out var requirement))
            {
                return CommandErrors.Usage("Invalid version requirement; use three-part release versions and comma-separated comparisons.");
            }
            if (!requirement.IsSatisfiedBy(current))
            {
                return CommandErrors.Execute(() => throw new InvalidDataException(
                    $"Governance Tool {current} does not satisfy version requirement '{Requirement}'."));
            }
        }

        Console.WriteLine(RepositoryBundle.ToolVersion);
        return 0;
    }
}
