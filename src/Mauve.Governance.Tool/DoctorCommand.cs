using System.CommandLine;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

internal static class DoctorCommand
{
    public static Command Create()
    {
        var root = new Option<string>("--root")
        {
            Description = "Enrolled repository directory to diagnose.",
            Required = true
        };
        var languageVersion = new Option<string>("--language-version")
        {
            Description = "Override the C# language version inferred from project files."
        };
        var define = new Option<string[]>("--define")
        {
            Description = "Add a C# preprocessor symbol; may be supplied more than once."
        };
        var command = new Command("doctor", "Report enforced and unavailable governance capabilities.");
        command.Options.Add(root);
        command.Options.Add(languageVersion);
        command.Options.Add(define);
        command.SetAction(parse =>
        {
            var path = parse.GetValue(root);
            if (string.IsNullOrWhiteSpace(path))
            {
                return CommandErrors.Usage("Specify --root.");
            }
            return CommandErrors.Execute(() =>
            {
                Console.WriteLine("Governance capabilities: managed asset ownership, profile validation, source declarations, test metadata analysis and TRX evidence tools are available.");
                var selected = RepositorySetup.CurrentProfile(path);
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
                return RepositorySetup.Run("validate", path, check: false,
                    parseOptions: new TraceabilityParseOptions(parse.GetValue(languageVersion),
                        parse.GetValue(define) ?? []));
            });
        });
        return command;
    }
}
