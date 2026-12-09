using Mauve.Cli.Declarations;
using Mauve.Cli.Definitions;
using Mauve.Cli.Validation;

namespace Mauve.Governance.Tool;

[CliCommand("update", Description = "Check or reconcile manifest-owned governance files.")]
internal sealed partial class UpdateCommand
{
    [CliArgument("root", Description = "Enrolled repository directory to reconcile.")]
    public string Root { get; init; } = "";

    [CliOption("check", Description = "Report pending changes without writing; excludes --apply.")]
    public bool Check { get; init; }

    [CliOption("apply", Description = "Apply changes to owned files; excludes --check.")]
    public bool Apply { get; init; }

    [CliOption("use-source-tool", Description = "Use the checkout Tool project instead of a pinned local tool.")]
    public bool UseSourceTool { get; init; }

    [CliOption("conflict-output", Description = "Export conflict inputs to a new directory outside the repository; requires --apply.")]
    public string? ConflictOutput { get; init; }

    [CliOption("resolution", Arity = OptionArity.RepeatedSingleCollection,
        Description = "Reviewed path=resolved-file pairs; resolved files require a sibling inputs.sha256.")]
    public IReadOnlyList<string>? Resolution { get; init; }

    [CliCrossValidator]
    private static ValueValidationOutcome RequireMode(bool check, bool apply) =>
        check != apply
            ? ValueValidationOutcome.Success
            : ValueValidationOutcome.Failure("update.mode",
                message: "Specify exactly one of --check or --apply.");

    [CliHandler]
    internal int Run() =>
        string.IsNullOrWhiteSpace(Root)
            ? CommandErrors.Usage("Specify a repository path.")
            : CommandErrors.Execute(() => RepositoryUpdater.Run(Root,
                new(Check, UseSourceTool, ConflictOutput, ParseResolutions())));

    private IReadOnlyDictionary<string, string> ParseResolutions()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var resolution in Resolution ?? [])
        {
            var pair = resolution.Split('=', 2);
            if (pair.Length != 2 || string.IsNullOrWhiteSpace(pair[1]) || !result.TryAdd(pair[0], pair[1]))
            {
                throw new InvalidDataException("Each --resolution must specify a unique path=resolved-file.");
            }
        }
        return result;
    }
}
