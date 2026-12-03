using System.CommandLine;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

internal static class ValidateCommand
{
    public static Command Create()
    {
        var root = new Option<string>("--root")
        {
            Description = "Enrolled repository directory to validate.",
            Required = true
        };
        var strict = new Option<bool>("--strict-planned")
        {
            Description = "Apply the active-document section and Security/Acceptance checks to Planned documents."
        };
        var languageVersion = new Option<string>("--language-version")
        {
            Description = "Override the C# language version inferred from project files."
        };
        var define = new Option<string[]>("--define")
        {
            Description = "Add a C# preprocessor symbol; may be supplied more than once."
        };
        var command = new Command("validate", "Check managed-file integrity and selected policy.");
        command.Options.Add(root);
        command.Options.Add(strict);
        command.Options.Add(languageVersion);
        command.Options.Add(define);
        command.SetAction(parse =>
        {
            var path = parse.GetValue(root);
            return string.IsNullOrWhiteSpace(path)
                ? CommandErrors.Usage("Specify --root.")
                : CommandErrors.Execute(() => RepositorySetup.Run("validate", path, check: false,
                    strictPlanned: parse.GetValue(strict),
                    parseOptions: new TraceabilityParseOptions(parse.GetValue(languageVersion),
                        parse.GetValue(define) ?? [])));
        });
        return command;
    }
}
