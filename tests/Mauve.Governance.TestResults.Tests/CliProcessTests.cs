using System.IO.Compression;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Mauve.Governance.Tool;

namespace Mauve.Governance.TestResults.Tests;

public sealed class CliProcessTests
{
    [Fact]
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Help_and_invalid_arguments_have_stable_exit_status()
    {
        var help = Run("--help-tree");
        Assert.Equal(0, help.ExitCode);
        Assert.Contains("repo", help.Output);
        Assert.Contains("evidence", help.Output);
        Assert.Contains("maintainer", help.Output);
        Assert.Contains("upgrade", help.Output);

        var missingProfile = Run("repo", "init", ".", "--bundle-version",
            RepositoryBundle.Version);
        Assert.Equal(2, missingProfile.ExitCode);
        Assert.Contains("MG-GOV-0001", missingProfile.Error);

        var incompatible = Run("repo", "update", ".", "--apply", "--check");
        Assert.Equal(2, incompatible.ExitCode);
        Assert.Contains("MG-GOV-0001", incompatible.Error);

        var unknown = Run("not-a-command");
        Assert.Equal(2, unknown.ExitCode);
        Assert.Contains("MG-GOV-0001", unknown.Error);

        var oldFlatCommand = Run("init", ".", "--profile", "core",
            "--bundle-version", RepositoryBundle.Version);
        Assert.Equal(2, oldFlatCommand.ExitCode);
        Assert.Contains("MG-GOV-0001", oldFlatCommand.Error);
    }

    [Fact]
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Every_command_argument_and_option_is_documented_in_help()
    {
        (string[] Path, string[] HelpText)[] commands =
        [
            (["repo", "init"], ["<root>", "Repository directory to enroll.", "--profile", "Policy profile: core or core-requirements.", "--bundle-version", "Exact current governance bundle version to install.", "--check", "Preview enrollment without writing files."]),
            (["repo", "update"], ["<root>", "Enrolled repository directory to reconcile.", "--check", "Report pending changes without writing; excludes --apply.", "--apply", "Apply changes to owned files; excludes --check."]),
            (["repo", "validate"], ["<root>", "Enrolled repository directory to validate.", "--strict-planned", "Apply active-document checks to Planned documents.", "--language-version", "Override the C# language version inferred from project files.", "--define", "Add a C# preprocessor symbol; may be supplied more than once."]),
            (["repo", "doctor"], ["<root>", "Enrolled repository directory to diagnose.", "--language-version", "Override the C# language version inferred from project files.", "--define", "Add a C# preprocessor symbol; may be supplied more than once."]),
            (["repo", "upgrade"], ["<root>", "Enrolled Git repository to update from a trusted release."]),
            (["evidence", "source", "generate"], ["<root>", "Source directory to scan for test metadata.", "<output>", "Path to the generated source-only JSON index.", "--check", "Compare with the existing index without writing.", "--language-version", "Override the C# language version inferred from project files.", "--define", "Add a C# preprocessor symbol; may be supplied more than once."]),
            (["evidence", "test", "import"], ["<trx...>", "One or more metadata-bearing TRX run files to import.", "--input", "Existing evidence report to extend.", "--output", "Path for the versioned JSON evidence report."]),
            (["maintainer", "release", "notes"], ["<root>", "Repository containing the annotated release tag and changelog.", "<tag>", "Annotated SemVer release tag, for example v0.16.0.", "--changelog", "Path to the Keep a Changelog document (default: CHANGELOG.md).", "--output", "Path to write the selected release notes."]),
            (["maintainer", "release", "evidence"], ["<directory>", "Release directory containing packages and dependency reports.", "--cache", "NuGet global packages directory used by the restore.", "--manifest", "Package manifest describing the release package IDs.", "--version", "Exact release package version.", "--name", "Human-readable release name.", "--repository", "HTTPS repository URL used as the SPDX namespace."]),
            (["maintainer", "packages", "verify"], ["<directory>", "Directory containing the packages to inspect.", "<version>", "Fallback expected package version; a manifest rule may override it.", "<manifest>", "Versioned JSON rules manifest describing the complete package set."])
        ];
        foreach (var (path, expectedText) in commands)
        {
            var help = Run([.. path, "--help"]);
            Assert.Equal(0, help.ExitCode);
            var text = string.Join(' ', help.Output.Split((char[]?)null,
                StringSplitOptions.RemoveEmptyEntries));
            foreach (var expected in expectedText)
            {
                Assert.Contains(expected, text);
            }
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-002")]
    public void Generate_check_ignores_comment_only_edits_but_detects_metadata_changes()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-generate-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "test.cs");
            var index = Path.Combine(directory, "index.json");
            const string test = """
                using Xunit;
                class C {
                    [Fact] [Trait("Feature", "FEAT-1")]
                    [Trait("Requirement", "FEAT-1-A")]
                    void Works() {}
                }
                """;
            File.WriteAllText(source, test);
            Assert.Equal(0, Run("evidence", "source", "generate", directory, index).ExitCode);
            var original = File.ReadAllText(index);

            File.WriteAllText(source, "// Notes about this file.\n\n" + test);
            Assert.Equal(0, Run("evidence", "source", "generate", directory, index, "--check").ExitCode);
            Assert.Equal(original, File.ReadAllText(index));

            File.WriteAllText(source, test.Replace("FEAT-1-A", "FEAT-1-B", StringComparison.Ordinal));
            var stale = Run("evidence", "source", "generate", directory, index, "--check");
            Assert.Equal(1, stale.ExitCode);
            Assert.Contains("MG-GOV-0002", stale.Error);
            Assert.Equal(original, File.ReadAllText(index));

            Assert.Equal(0, Run("evidence", "source", "generate", directory, index).ExitCode);
            Assert.Equal(0, Run("evidence", "source", "generate", directory, index, "--check").ExitCode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Doctor_reports_capabilities_even_when_repository_validation_fails()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-doctor-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var result = Run("repo", "doctor", directory);

            Assert.NotEqual(0, result.ExitCode);
            Assert.Contains("Governance capabilities:", result.Output);
            Assert.Contains("MG-GOV-0002", result.Error);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-06")]
    [Trait("Requirement", "FEAT-06-002")]
    public void Verify_packages_checks_exact_set_contents_and_manifest_fields()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-packages-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var packageDirectory = Path.Combine(directory, "packages");
            Directory.CreateDirectory(packageDirectory);
            WritePackage(Path.Combine(packageDirectory, "Example.1.0.0.nupkg"));
            var manifest = Path.Combine(directory, "manifest.json");
            const string validManifest = """
                {
                  "schemaVersion": 1,
                  "packages": [
                    { "id": "Example", "licenseExpression": "MIT" }
                  ]
                }
                """;
            File.WriteAllText(manifest, validManifest);

            var verified = Run("maintainer", "packages", "verify", packageDirectory,
                "1.0.0", manifest);

            Assert.Equal(0, verified.ExitCode);
            Assert.Contains("Verified 1 packages", verified.Output);

            using (var archive = ZipFile.Open(Path.Combine(packageDirectory, "Example.1.0.0.nupkg"), ZipArchiveMode.Update))
            {
                archive.GetEntry("LICENSE")!.Delete();
            }
            Assert.Equal(1, Run("maintainer", "packages", "verify", packageDirectory,
                "1.0.0", manifest).ExitCode);
            File.WriteAllText(manifest, validManifest.Replace(
                "\"licenseExpression\": \"MIT\"", "\"licenseExpression\": \"MIT\", \"requireLicenseFile\": false", StringComparison.Ordinal));
            Assert.Equal(0, Run("maintainer", "packages", "verify", packageDirectory,
                "1.0.0", manifest).ExitCode);

            File.WriteAllText(manifest, validManifest.Replace(
                "\"schemaVersion\": 1,", "\"schemaVersion\": 1,\n  \"unknown\": true,", StringComparison.Ordinal));
            var invalid = Run("maintainer", "packages", "verify", packageDirectory,
                "1.0.0", manifest);
            Assert.Equal(1, invalid.ExitCode);
            Assert.Contains("MG-GOV-0002", invalid.Error);

            File.WriteAllText(manifest, validManifest);
            File.WriteAllText(Path.Combine(packageDirectory, "Unexpected.1.0.0.nupkg"), "not a package");
            var extra = Run("maintainer", "packages", "verify", packageDirectory,
                "1.0.0", manifest);
            Assert.Equal(1, extra.ExitCode);
            Assert.Contains("Expected 1 package files", extra.Error);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-06")]
    [Trait("Requirement", "FEAT-06-002")]
    public void Verify_packages_supports_rule_versions_dependency_ranges_and_tool_deps_json_pins()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-package-versions-{Guid.NewGuid():N}");
        var packageDirectory = Path.Combine(directory, "packages");
        Directory.CreateDirectory(packageDirectory);
        try
        {
            var toolPackage = Path.Combine(packageDirectory, "Tool.0.16.0.nupkg");
            WritePackage(toolPackage, "Tool", "0.16.0",
                """<dependencies><dependency id="Base" version="[1.2.0, )" /></dependencies>""");
            WritePackageEntry(toolPackage, "tools/net10.0/any/Mauve.Governance.Tool.dll", "tool");
            WritePackageEntry(toolPackage, "tools/net10.0/any/Mauve.Governance.Templates.dll", "templates");
            WritePackageEntry(toolPackage, "tools/net10.0/any/Mauve.Governance.Tool.deps.json",
                """{"libraries":{"Mauve.Governance.Templates/0.17.0":{"type":"project"}}}""");
            WritePackage(Path.Combine(packageDirectory, "Templates.0.17.0.nupkg"),
                "Templates", "0.17.0");
            var manifest = Path.Combine(directory, "manifest.json");
            const string validManifest = """
                {
                  "schemaVersion": 1,
                  "packages": [
                    {
                      "id": "Tool",
                      "requiredFiles": [
                        "tools/net10.0/any/Mauve.Governance.Tool.dll",
                        "tools/net10.0/any/Mauve.Governance.Templates.dll"
                      ],
                      "dependencies": [{ "id": "Base", "version": "1.2.0" }],
                      "depsJsonDependencies": [{ "id": "Mauve.Governance.Templates", "version": "0.17.0" }]
                    },
                    { "id": "Templates", "expectedVersion": "0.17.0" }
                  ]
                }
                """;
            File.WriteAllText(manifest, validManifest);

            var verified = Run("maintainer", "packages", "verify", packageDirectory, "0.16.0", manifest);
            Assert.Equal(0, verified.ExitCode);

            File.WriteAllText(manifest, validManifest.Replace(
                "\"version\": \"1.2.0\"", "\"version\": \"1.2.1\"", StringComparison.Ordinal));
            Assert.Equal(1, Run("maintainer", "packages", "verify", packageDirectory,
                "0.16.0", manifest).ExitCode);

            File.WriteAllText(manifest, validManifest);
            WritePackageEntry(toolPackage, "tools/net10.0/any/Mauve.Governance.Tool.deps.json",
                """{"libraries":{"Mauve.Governance.Templates/0.18.0":{"type":"project"}}}""");
            var wrongPin = Run("maintainer", "packages", "verify", packageDirectory, "0.16.0", manifest);
            Assert.Equal(1, wrongPin.ExitCode);
            Assert.Contains("missing exact dependency Mauve.Governance.Templates/0.17.0", wrongPin.Error);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-06")]
    [Trait("Requirement", "FEAT-06-001")]
    public void Release_notes_requires_annotated_tag_and_writes_the_matching_section()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-release-notes-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllText(Path.Combine(directory, "CHANGELOG.md"), """
                # Changelog

                ## [Unreleased]

                ## [0.1.0] - 2025-01-02

                ### Added

                - Release notes are extracted.
                """);
            RunGit(directory, "init", "-q");
            RunGit(directory, "config", "user.name", "Test");
            RunGit(directory, "config", "user.email", "test@example.invalid");
            RunGit(directory, "add", "CHANGELOG.md");
            RunGit(directory, "commit", "-m", "test");
            RunGit(directory, "tag", "-a", "v0.1.0", "-m", "Release v0.1.0");

            var outputFile = Path.Combine(directory, "artifacts", "notes.md");
            var release = Run("maintainer", "release", "notes", directory, "v0.1.0",
                "--output", outputFile);

            Assert.Equal(0, release.ExitCode);
            Assert.Contains("0.1.0", release.Output);
            Assert.Contains("Release notes are extracted.", File.ReadAllText(outputFile));

            RunGit(directory, "tag", "v0.1.1");
            var lightweight = Run("maintainer", "release", "notes", directory, "v0.1.1");
            Assert.Equal(1, lightweight.ExitCode);
            Assert.Contains("must exist and be annotated", lightweight.Error);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-06")]
    [Trait("Requirement", "FEAT-06-002")]
    public void Release_evidence_records_licenses_and_dependencies_and_rejects_findings()
    {
        var root = Path.Combine(Path.GetTempPath(), $"governance-release-evidence-{Guid.NewGuid():N}");
        var release = Path.Combine(root, "release");
        var cache = Path.Combine(root, "cache");
        Directory.CreateDirectory(release);
        var dependencyDirectory = Path.Combine(cache, "thirdparty", "1.0.0");
        Directory.CreateDirectory(dependencyDirectory);
        try
        {
            EvidencePackage(Path.Combine(release, "Example.1.0.0.nupkg"), "Example",
                """<license type="expression">MIT</license><dependencies><dependency id="ThirdParty" version="[1.0.0]" /></dependencies>""");
            EvidencePackage(Path.Combine(release, "Templates.0.17.0.nupkg"), "Templates",
                """<license type="expression">MIT</license>""", "0.17.0");
            EvidencePackage(Path.Combine(dependencyDirectory, "thirdparty.1.0.0.nupkg"), "ThirdParty",
                """<license type="expression">Apache-2.0</license>""");
            var manifest = Path.Combine(root, "manifest.json");
            File.WriteAllText(manifest,
                """{"schemaVersion":1,"packages":[{"id":"Example"},{"id":"Templates","expectedVersion":"0.17.0"}]}""");
            File.WriteAllText(Path.Combine(release, "dependencies.json"),
                """{"version":1,"projects":[{"path":"Example.csproj","frameworks":[{"framework":"net10.0","topLevelPackages":[{"id":"ThirdParty","resolvedVersion":"1.0.0"}]}]}]}""");
            var vulnerabilities = Path.Combine(release, "vulnerabilities.json");
            File.WriteAllText(vulnerabilities, """{"version":1,"projects":[{"path":"NoFindings.csproj"}]}""");
            string[] arguments = ["maintainer", "release", "evidence", release, "--cache", cache,
                "--manifest", manifest, "--version", "1.0.0", "--name", "Example",
                "--repository", "https://github.com/example/project"];

            var success = Run(arguments);
            Assert.Equal(0, success.ExitCode);
            using var licenses = JsonDocument.Parse(File.ReadAllText(Path.Combine(release, "licenses.json")));
            Assert.Equal(3, licenses.RootElement.GetArrayLength());
            Assert.Contains(licenses.RootElement.EnumerateArray(), license =>
                license.GetProperty("id").GetString() == "Templates" &&
                license.GetProperty("version").GetString() == "0.17.0");
            using var sbom = JsonDocument.Parse(File.ReadAllText(Path.Combine(release, "sbom.spdx.json")));
            Assert.Equal(3, sbom.RootElement.GetProperty("packages").GetArrayLength());
            Assert.Contains(sbom.RootElement.GetProperty("packages").EnumerateArray(), package =>
                package.GetProperty("name").GetString() == "Templates" &&
                package.GetProperty("versionInfo").GetString() == "0.17.0");
            Assert.Contains(sbom.RootElement.GetProperty("relationships").EnumerateArray(),
                relationship => relationship.GetProperty("relationshipType").GetString() == "DEPENDS_ON");

            File.WriteAllText(vulnerabilities,
                """{"version":1,"projects":[{"path":"Example.csproj","frameworks":[{"framework":"net10.0","topLevelPackages":[{"id":"ThirdParty","resolvedVersion":"1.0.0"}]}]}]}""");
            var rejected = Run(arguments);
            Assert.Equal(1, rejected.ExitCode);
            Assert.Contains("findings require review", rejected.Error);

            File.WriteAllText(vulnerabilities, """{"version":1}""");
            Assert.Equal(1, Run(arguments).ExitCode);

            File.WriteAllText(vulnerabilities, """{"version":1,"projects":[]}""");
            File.Delete(Path.Combine(release, "Example.1.0.0.nupkg"));
            EvidencePackage(Path.Combine(release, "Example.1.0.0.nupkg"), "Example", "");
            var missingLicense = Run(arguments);
            Assert.Equal(1, missingLicense.ExitCode);
            Assert.Contains("needs an SPDX license expression", missingLicense.Error);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void EvidencePackage(string path, string id, string metadata, string version = "1.0.0")
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using var writer = new StreamWriter(archive.CreateEntry($"{id}.nuspec").Open(), Encoding.UTF8);
        writer.Write($"<package><metadata><id>{id}</id><version>{version}</version>{metadata}</metadata></package>");
    }

    [Fact]
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Positional_trx_files_import_separate_runs()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-cli-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var first = Path.Combine(directory, "first.trx");
            var second = Path.Combine(directory, "second.trx");
            var report = Path.Combine(directory, "report.json");
            File.WriteAllText(first, Trx("first"));
            File.WriteAllText(second, Trx("second"));

            var result = Run("evidence", "test", "import", first, second, "--output", report);
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Imported 2 distinct TRX runs", result.Output);
            Assert.True(File.Exists(report));

            var collision = Run("evidence", "test", "import", first, "--output", first);
            Assert.Equal(2, collision.ExitCode);
            Assert.Contains("MG-GOV-0001", collision.Error);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string Trx(string id) =>
        $"<TestRun id=\"{id}\"><TestDefinitions><UnitTest id=\"test\" name=\"test\"><Properties>" +
        "<Property Name=\"Feature\" Value=\"FEAT-01\"/>" +
        "<Property Name=\"Requirement\" Value=\"FEAT-01-002\"/>" +
        "</Properties></UnitTest></TestDefinitions><Results>" +
        "<UnitTestResult testId=\"test\" testName=\"test\" outcome=\"Passed\"/></Results></TestRun>";

    private static void WritePackage(string path, string id = "Example", string version = "1.0.0",
        string metadata = "")
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
        Add($"{id}.nuspec", $"""
            <?xml version="1.0"?>
            <package><metadata>
              <id>{id}</id><version>{version}</version>{metadata}
              <license type="expression">MIT</license>
            </metadata></package>
            """);
        Add("README.md", $"{id} package.");
        Add("LICENSE", "MIT.");

        void Add(string name, string content)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open(), Encoding.UTF8);
            writer.Write(content);
        }
    }

    private static void WritePackageEntry(string path, string name, string content)
    {
        using var archive = ZipFile.Open(path, ZipArchiveMode.Update);
        archive.GetEntry(name)?.Delete();
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), Encoding.UTF8);
        writer.Write(content);
    }

    private static void RunGit(string directory, params string[] arguments)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} failed: {error}");
    }

    private static (int ExitCode, string Output, string Error) Run(params string[] arguments)
    {
        var assembly = typeof(RepositoryBundle).Assembly.Location;
        var testAssembly = typeof(CliProcessTests).Assembly.Location;
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.ArgumentList.Add("exec");
        start.ArgumentList.Add("--runtimeconfig");
        start.ArgumentList.Add(Path.ChangeExtension(testAssembly, ".runtimeconfig.json"));
        start.ArgumentList.Add("--depsfile");
        start.ArgumentList.Add(Path.ChangeExtension(testAssembly, ".deps.json"));
        start.ArgumentList.Add(assembly);
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        Assert.True(process.WaitForExit(30_000), "Governance CLI did not exit within 30 seconds.");
        return (process.ExitCode, output, error);
    }
}
