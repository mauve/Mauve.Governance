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
    public void Version_reports_tool_package_version()
    {
        var result = Run("--version");
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(RepositoryBundle.ToolVersion, result.Output.Trim());
        Assert.Empty(result.Error);
        Assert.Contains("--version", Run("--help").Output);
        Assert.Equal(2, Run().ExitCode);
    }

    [Fact]
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Version_requirement_checks_all_comparisons_and_rejects_invalid_input()
    {
        var current = RepositoryBundle.ToolVersion;
        var accepted = Run("version", "--require", $">={current},<={current},!0.0.0");
        Assert.Equal(0, accepted.ExitCode);
        Assert.Equal(current, accepted.Output.Trim());
        Assert.Equal(0, Run("version", "--require", $">0.0.0,<99.0.0,!=0.0.0,={current},{current}").ExitCode);

        foreach (var expression in new[] { $">{current}", $"!{current}", $"!={current}", "<0.0.0" })
        {
            var rejected = Run("version", "--require", expression);
            Assert.Equal(1, rejected.ExitCode);
            Assert.Contains("does not satisfy", rejected.Error);
            Assert.Empty(rejected.Output);
        }

        foreach (var expression in new[] { "", ">=0.19", "0.19.0-preview", ">=0.0.0,", $">{current},not-a-version" })
        {
            var invalid = Run("version", "--require", expression);
            Assert.Equal(2, invalid.ExitCode);
            Assert.Contains("MG-GOV-0001", invalid.Error);
        }
        Assert.Equal(current, Run("version").Output.Trim());
    }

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
    public void Conflict_options_parse_and_repeated_resolution_paths_are_validated()
    {
        var directory = Path.Combine(Path.GetTempPath(), "governance-conflict-cli-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            RepositoryInitializer.Run(directory, new("core", RepositoryBundle.Version));
            var result = Run("repo", "update", directory, "--check", "--conflict-output", directory + "-export");
            Assert.Equal(1, result.ExitCode);
            Assert.Contains("--conflict-output requires --apply", result.Error);
            result = Run("repo", "update", directory, "--apply", "--resolution", "style-guide.md=one",
                "--resolution", "style-guide.md=two");
            Assert.Equal(1, result.ExitCode);
            Assert.Contains("unique path=resolved-file", result.Error);
            result = Run("repo", "update", directory, "--check", "--resolution", "style-guide.md=one",
                "--resolution", ".editorconfig=two");
            Assert.Equal(1, result.ExitCode);
            Assert.Contains("without a current conflict", result.Error);
            Assert.Equal(0, Run("repo", "update", directory, "--check").ExitCode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Every_command_argument_and_option_is_documented_in_help()
    {
        (string[] Path, string[] HelpText)[] commands =
        [
            (["version"], ["--require", "Require comma-separated version comparisons"]),
            (["repo", "init"], ["<root>", "Repository directory to enroll.", "--profile", "Policy profile: core or core-requirements.", "--bundle-version", "Exact bundle version supported by this Tool.", "--check", "Preview enrollment without writing files."]),
            (["repo", "update"], ["<root>", "Enrolled repository directory to reconcile.", "--check", "Report pending changes without writing; excludes --apply.", "--apply", "Apply changes to owned files; excludes --check.", "--use-source-tool", "Use the checkout Tool project instead of a pinned local tool."]),
            (["repo", "validate"], ["<root>", "Enrolled repository directory to validate.", "--strict-planned", "Apply active-document checks to Planned documents.", "--language-version", "Use this C# language version instead of the project setting.", "--define", "Add a C# preprocessor symbol. Use this option more than once to add multiple symbols."]),
            (["repo", "doctor"], ["<root>", "Enrolled repository to inspect.", "--language-version", "Use this C# language version instead of the project setting.", "--define", "Add a C# preprocessor symbol. Use this option more than once to add multiple symbols."]),
            (["repo", "upgrade"], ["<root>", "Enrolled Git repository to update from a trusted release.", "--from-running-tool", "Apply and stage this already verified Tool without invoking the installed Tool."]),
            (["evidence", "source", "generate"], ["<root>", "Source directory to scan for test metadata.", "<output>", "Path to the generated source-only JSON index.", "--check", "Compare with the existing index without writing.", "--language-version", "Use this C# language version instead of the project setting.", "--define", "Add a C# preprocessor symbol. Use this option more than once to add multiple symbols."]),
            (["evidence", "source", "diff"], ["<base>", "Path to the base source-only JSON index.", "<head>", "Path to the head source-only JSON index.", "--base-root", "Base repository containing feature titles.", "--head-root", "Head repository containing feature titles."]),
            (["evidence", "test", "import"], ["<trx...>", "One or more metadata-bearing TRX run files to import.", "--input", "Existing evidence report to extend.", "--validation-target", "Configured target where every supplied TRX file was run.", "--root", "--output", "Path for the versioned JSON evidence report."]),
            (["evidence", "matrix"], ["<root>", "--automated", "--manual", "--procedure", "--output", "--verify", "--define", "--language-version"]),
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
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Cli_reference_lists_each_command_with_its_current_syntax()
    {
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../docs/cli.md"));
        var reference = File.ReadAllText(path);
        string[] entries =
        [
            "| `repo init` | `<root> --profile <name> --bundle-version <version> [--check]` |",
            "| `repo update` | `<root> (--check \\| --apply) [--use-source-tool] [--conflict-output <new-external-directory>] [--resolution <target>=<resolved-file>...]` |",
            "| `repo validate` | `<root> [--strict-planned] [--language-version <version>] [--define <symbol>...]` |",
            "| `repo doctor` | `<root> [--language-version <version>] [--define <symbol>...]` |",
            "| `repo upgrade` | `<root> [--from-running-tool]` |",
            "| `evidence source generate` | `<root> <output> [--check] [--language-version <version>] [--define <symbol>...]` |",
            "| `evidence source diff` | `<base> <head> [--base-root <root>] [--head-root <root>]` |",
            "| `evidence test import` | `<trx>... --validation-target <id> --output <report> [--input <report>]` |",
            "| `evidence matrix` | `<root> --output <report> [--automated <report>] [--manual <report>] [--procedure <report>] [--verify]` |",
            "| `maintainer release notes` | `<root> <tag> [--changelog <path>] [--output <path>]` |",
            "| `maintainer release evidence` | `<directory> --cache <path> --manifest <path> --version <version> --name <name> --repository <url>` |",
            "| `maintainer packages verify` | `<directory> <version> <manifest>` |"
        ];

        foreach (var entry in entries)
        {
            Assert.Contains(entry, reference);
        }

        Assert.Contains("not full policy validation", reference);
        Assert.Contains("report-only", reference);
        Assert.Contains("does not run tests", reference);
    }

    [Fact]
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Repository_validation_reports_managed_version_and_feature_counts()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-validate-report-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            WriteValidationReportRepository(directory);
            var result = Run("repo", "validate", directory);
            Assert.True(result.ExitCode == 0, result.Error);
            Assert.Contains($"Template version: {RepositoryBundle.Version}", result.Output);
            Assert.Contains("Active Features: valid", result.Output);
            Assert.Contains("  FEAT-01: valid, 2 requirements", result.Output);
            Assert.Contains("Planned Features: valid", result.Output);
            Assert.Contains("  FEAT-05: valid, 1 requirements", result.Output);
            Assert.Contains("Lifecycle checks only; planned work is not evidence.", result.Output);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-003")]
    public void Repository_validation_reports_target_usage_and_declared_method_counts()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-validate-targets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            WriteValidationReportRepository(directory);
            var result = Run("repo", "validate", directory);
            Assert.True(result.ExitCode == 0, result.Error);
            Assert.Contains("Target portable: 2 requirements", result.Output);
            Assert.Contains("Target azure: no usage", result.Output);
            Assert.Contains("Waived: 1", result.Output);
            Assert.Contains("Manual: 1", result.Output);
            Assert.Contains("Method counts are declarations, not test-run evidence.", result.Output);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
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
            var generated = Run("evidence", "source", "generate", directory, index);
            Assert.Equal(0, generated.ExitCode);
            Assert.Contains("Source-only traceability: 1 tests, 1 features. Not run evidence.", generated.Output);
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
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-002")]
    public void Generate_reports_declared_test_counts_by_feature_and_requirement()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-generate-report-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "test.cs");
            var index = Path.Combine(directory, "index.json");
            File.WriteAllText(source, """
                using Xunit;
                class C {
                    [Theory] [InlineData(1)] [InlineData(2)]
                    [Trait("Feature", "FEAT-1")]
                    [Trait("Requirement", "FEAT-1-A")] [Trait("Requirement", "FEAT-1-B")]
                    void First(int value) {}
                    [Fact] [Trait("Feature", "FEAT-1")] [Trait("Requirement", "FEAT-1-A")]
                    void Second() {}
                    [Fact] [Trait("Feature", "FEAT-2")]
                    void Third() {}
                }
                """);
            var result = Run("evidence", "source", "generate", directory, index);
            Assert.True(result.ExitCode == 0, result.Error);
            Assert.StartsWith("## Source-only test declarations", result.Output);
            Assert.Contains("not test-run evidence", result.Output);
            Assert.Contains("### FEAT-1: 2 tests", result.Output);
            Assert.Contains("- FEAT-1-A: 2 tests", result.Output);
            Assert.Contains("- FEAT-1-B: 1 test", result.Output);
            Assert.Contains("### FEAT-2: 1 test", result.Output);
            Assert.Contains("No requirements declared.", result.Output);
            Assert.EndsWith("**Summary:** Source-only traceability: 3 tests, 2 features. Not run evidence." +
                Environment.NewLine, result.Output);
            var check = Run("evidence", "source", "generate", directory, index, "--check");
            Assert.Equal(0, check.ExitCode);
            Assert.Equal(result.Output, check.Output);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-002")]
    public void Generate_reports_empty_source_index_without_feature_counts()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-generate-empty-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var result = Run("evidence", "source", "generate", directory, Path.Combine(directory, "index.json"));
            Assert.Equal(0, result.ExitCode);
            Assert.StartsWith("## Source-only test declarations", result.Output);
            Assert.DoesNotContain("### FEAT-", result.Output);
            Assert.Contains("**Summary:** Source-only traceability: 0 tests, 0 features. Not run evidence.", result.Output);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-002")]
    public void Source_diff_reports_added_removed_and_changed_declarations_as_markdown()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-source-diff-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "test.cs");
            var before = Path.Combine(directory, "before.json");
            var after = Path.Combine(directory, "after.json");
            File.WriteAllText(source, """
                using Xunit;
                class C {
                    [Fact] [Trait("Feature", "FEAT-1")] void Removed() {}
                    [Theory] [Trait("Feature", "FEAT-1")] void Changed(int x) {}
                }
                """);
            Assert.Equal(0, Run("evidence", "source", "generate", directory, before).ExitCode);
            File.WriteAllText(source, """
                using Xunit;
                class C {
                    [Fact] [Trait("Feature", "FEAT-1")] void Added() {}
                    [Theory] [InlineData(2)] [Trait("Feature", "FEAT-1")] void Changed(int x) {}
                }
                """);
            Assert.Equal(0, Run("evidence", "source", "generate", directory, after).ExitCode);

            var result = Run("evidence", "source", "diff", before, after);
            Assert.True(result.ExitCode == 0, result.Error);
            Assert.Contains("Source-only declarations; not test-run evidence.", result.Output);
            Assert.Contains("Added: 1; removed: 1; modified: 1.", result.Output);
            Assert.Contains("### Feature: FEAT-1 (title unavailable)", result.Output);
            Assert.Contains("| No requirement |  | 1 | 1 | 1 |", result.Output);
            Assert.Contains("**Added:**", result.Output);
            Assert.Contains("**Removed:**", result.Output);
            Assert.Contains("**Modified:**", result.Output);
            Assert.Contains("Cases:", result.Output);
            Assert.Contains("InlineData", result.Output);

            var unchanged = Run("evidence", "source", "diff", after, after);
            Assert.Equal(0, unchanged.ExitCode);
            Assert.Contains("No source test declaration changes.", unchanged.Output);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-002")]
    public void Source_diff_reports_each_declared_feature_without_requirement_links()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-source-diff-features-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var source = Path.Combine(directory, "test.cs");
            var before = Path.Combine(directory, "before.json");
            var after = Path.Combine(directory, "after.json");
            File.WriteAllText(source, """
                using Xunit;
                class C {
                    [Fact] [Trait("Feature", "FEAT-1")] [Trait("Feature", "FEAT-2")]
                    void MultiFeature() {}
                }
                """);
            Assert.Equal(0, Run("evidence", "source", "generate", directory, before).ExitCode);
            File.WriteAllText(source, """
                using Xunit;
                class C {
                    [Fact] [Trait("Feature", "FEAT-1")]
                    void MultiFeature() {}
                }
                """);
            Assert.Equal(0, Run("evidence", "source", "generate", directory, after).ExitCode);

            var result = Run("evidence", "source", "diff", before, after);
            Assert.True(result.ExitCode == 0, result.Error);
            Assert.Contains("### Feature: FEAT-2 (title unavailable)", result.Output);
            Assert.Contains("| No requirement |  | 0 | 1 | 0 |", result.Output);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-002")]
    public void Source_diff_includes_target_changes_and_rejects_invalid_indexes()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-source-diff-invalid-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            var before = Path.Combine(directory, "before.json");
            var after = Path.Combine(directory, "after.json");
            const string test = """
                {"id":"test`id","framework":"xunit","path":"test.cs","feature":null,
                 "requirements":[],"cases":[],"validationTargets":[]}
                """;
            var index = """{"schemaVersion":2,"diagnostics":[],"tests":[""" + test + "]}";
            File.WriteAllText(before, index);
            File.WriteAllText(after, index.Replace("\"validationTargets\":[]",
                "\"validationTargets\":[\"portable\"]", StringComparison.Ordinal));
            var result = Run("evidence", "source", "diff", before, after);
            Assert.True(result.ExitCode == 0, result.Error);
            Assert.Contains("| No requirement |  | 0 | 0 | 1 |", result.Output);
            Assert.Contains("`` test`id ``", result.Output);
            Assert.Contains("Validation targets:", result.Output);
            Assert.Contains("portable", result.Output);

            foreach (var invalid in new[]
            {
                index.Replace("\"schemaVersion\":2", "\"schemaVersion\":\"2\"", StringComparison.Ordinal),
                index.Replace("\"validationTargets\":[]", "\"validationTargets\":null", StringComparison.Ordinal),
                index.Replace("\"diagnostics\":[]", "\"diagnostics\":[{}]", StringComparison.Ordinal),
                """{"schemaVersion":2,"diagnostics":[],"tests":[""" + test + "," + test + "]}"
            })
            {
                File.WriteAllText(after, invalid);
                var rejected = Run("evidence", "source", "diff", before, after);
                Assert.Equal(1, rejected.ExitCode);
                Assert.Contains("MG-GOV-0002", rejected.Error);
                Assert.DoesNotContain("## Source declaration changes", rejected.Output);
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-002")]
    public void Source_diff_groups_changed_links_with_head_and_base_titles()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-source-diff-groups-{Guid.NewGuid():N}");
        var beforeRoot = Path.Combine(directory, "before");
        var afterRoot = Path.Combine(directory, "after");
        Directory.CreateDirectory(beforeRoot);
        Directory.CreateDirectory(afterRoot);
        try
        {
            WriteValidationReportRepository(beforeRoot);
            WriteValidationReportRepository(afterRoot);
            var headDoc = Path.Combine(afterRoot, "docs/Requirements/FEAT-01-Active.md");
            File.WriteAllText(headDoc, File.ReadAllText(headDoc)
                .Replace("# FEAT-01: Active", "# FEAT-01: Updated feature", StringComparison.Ordinal)
                .Replace("### FEAT-01-001 - Manual", "### FEAT-01-001 - Head | <script>", StringComparison.Ordinal)
                .Replace("""
                    ### FEAT-01-002 - Waived
                    **Acceptance:** Waivers are counted.
                    **Security:** Waivers remain explicit.

                    """, "", StringComparison.Ordinal));
            const string common = """
                using Xunit;
                class C {
                    [Fact] [Trait("Feature", "FEAT-05")] [Trait("Requirement", "FEAT-05-001")]
                    void Unchanged() {}
                """;
            File.WriteAllText(Path.Combine(beforeRoot, "test.cs"), common + """
                    [Fact] [Trait("Feature", "FEAT-01")]
                    [Trait("Requirement", "FEAT-01-001")] [Trait("Requirement", "FEAT-01-002")]
                    void Changed() {}
                    [Fact] [Trait("Feature", "FEAT-01")] [Trait("Requirement", "FEAT-01-001")]
                    void Removed() {}
                }
                """);
            File.WriteAllText(Path.Combine(afterRoot, "test.cs"), common + """
                    [Fact] [Trait("Feature", "FEAT-01")] [Trait("Requirement", "FEAT-01-002")]
                    void Changed() {}
                    [Fact] [Trait("Feature", "FEAT-01")]
                    [Trait("Requirement", "FEAT-01-001")] [Trait("Requirement", "FEAT-01-002")]
                    void Added() {}
                }
                """);
            var before = Path.Combine(directory, "before.json");
            var after = Path.Combine(directory, "after.json");
            Assert.Equal(0, Run("evidence", "source", "generate", beforeRoot, before).ExitCode);
            Assert.Equal(0, Run("evidence", "source", "generate", afterRoot, after).ExitCode);

            var result = Run("evidence", "source", "diff", before, after,
                "--base-root", beforeRoot, "--head-root", afterRoot);
            Assert.True(result.ExitCode == 0, result.Error);
            Assert.Contains("### Feature: FEAT-01 Updated feature", result.Output);
            Assert.Contains("| FEAT-01-001 | Head", result.Output);
            Assert.DoesNotContain("<script>", result.Output);
            Assert.Contains("| 1 | 2 | 0 |", result.Output);
            Assert.Contains("| FEAT-01-002 | Waived | 1 | 0 | 1 |", result.Output);
            Assert.Contains("#### FEAT-01-001", result.Output);
            Assert.Contains("#### FEAT-01-002", result.Output);
            Assert.DoesNotContain("### Feature: FEAT-05", result.Output);
            Assert.Contains("## Summary", result.Output);
            Assert.Contains("Added: 1; removed: 1; modified: 1.", result.Output);

            File.WriteAllText(Path.Combine(afterRoot, "docs/Requirements/FEAT-01-Other.md"),
                File.ReadAllText(headDoc)
                    .Replace("# FEAT-01: Updated feature", "# FEAT-01: Conflicting feature", StringComparison.Ordinal)
                    .Replace("FEAT-01-001", "FEAT-01-003", StringComparison.Ordinal));
            var ambiguous = Run("evidence", "source", "diff", before, after,
                "--base-root", beforeRoot, "--head-root", afterRoot);
            Assert.True(ambiguous.ExitCode == 0, ambiguous.Error);
            Assert.Contains("### Feature: FEAT-01 (title unavailable)", ambiguous.Output);
            Assert.DoesNotContain("### Feature: FEAT-01 Active", ambiguous.Output);

            var missingRoot = Run("evidence", "source", "diff", before, after,
                "--base-root", Path.Combine(directory, "missing"));
            Assert.Equal(1, missingRoot.ExitCode);
            Assert.Contains("MG-GOV-0002", missingRoot.Error);
            Assert.DoesNotContain("## Source declaration changes", missingRoot.Output);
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
            Assert.Equal(0, RepositoryInitializer.Run(directory, new("core", RepositoryBundle.Version)));

            var result = Run("evidence", "test", "import", first, second, "--root", directory,
                "--validation-target", "portable", "--output", report);
            Assert.Equal(0, result.ExitCode);
            Assert.Contains("Imported 2 distinct TRX runs", result.Output);
            Assert.True(File.Exists(report));

            var collision = Run("evidence", "test", "import", first, "--root", directory,
                "--validation-target", "portable", "--output", first);
            Assert.Equal(2, collision.ExitCode);
            Assert.Contains("MG-GOV-0001", collision.Error);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Planned_requirement_links_are_imported_but_excluded_from_active_matrix()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-planned-links-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            WriteValidationReportRepository(directory);
            File.WriteAllText(Path.Combine(directory, "docs/Requirements/Planned/FEAT-06-No-Requirements.md"), """
                # FEAT-06: Future feature without requirements
                ## Status
                **PLANNED**
                """);
            var trx = Path.Combine(directory, "mixed.trx");
            var report = Path.Combine(directory, "evidence.json");
            var output = Path.Combine(directory, "matrix.json");
            var content = Trx("mixed").Replace(
                    "<Property Name=\"Requirement\" Value=\"FEAT-01-002\"/>",
                    "<Property Name=\"Requirement\" Value=\"FEAT-01-002\"/>" +
                    "<Property Name=\"Feature\" Value=\"FEAT-05\"/>" +
                    "<Property Name=\"Requirement\" Value=\"FEAT-05|FEAT-05-001\"/>",
                    StringComparison.Ordinal);
            File.WriteAllText(trx, content);

            var imported = Run("evidence", "test", "import", trx, "--root", directory,
                "--validation-target", "portable", "--output", report);
            Assert.True(imported.ExitCode == 0, imported.Error);
            using (var json = JsonDocument.Parse(File.ReadAllText(report)))
            {
                Assert.True(json.RootElement.TryGetProperty("Runs", out var runs),
                    File.ReadAllText(report));
                Assert.True(runs[0].TryGetProperty("Tests", out var tests),
                    File.ReadAllText(report));
                var test = tests[0];
                Assert.True(test.TryGetProperty("Features", out var features),
                    File.ReadAllText(report));
                Assert.Equal(2, features.GetArrayLength());
                Assert.True(test.TryGetProperty("RequirementLinks", out var requirementLinks),
                    File.ReadAllText(report));
                Assert.Contains(requirementLinks.EnumerateArray(),
                    link => link.GetProperty("Requirement").GetString() == "FEAT-05-001");
            }

            var matrix = Run("evidence", "matrix", directory, "--automated", report, "--output", output);
            Assert.True(matrix.ExitCode == 0, matrix.Error);
            using (var json = JsonDocument.Parse(File.ReadAllText(output)))
            {
                var cells = json.RootElement.GetProperty("cells").EnumerateArray().ToArray();
                Assert.DoesNotContain(cells, cell =>
                    cell.GetProperty("requirement").GetString() == "FEAT-05-001");
                Assert.Contains(cells, cell =>
                    cell.GetProperty("requirement").GetString() == "FEAT-01-002");
            }

            File.WriteAllText(trx, content.Replace("FEAT-05-001", "FEAT-99-001", StringComparison.Ordinal));
            var unknown = Run("evidence", "test", "import", trx, "--root", directory,
                "--validation-target", "portable", "--output", Path.Combine(directory, "unknown.json"));
            Assert.Equal(1, unknown.ExitCode);
            Assert.Contains("unknown requirement 'FEAT-99-001'", unknown.Error);

            var featureOnlyTrx = Path.Combine(directory, "planned-feature-only.trx");
            var featureOnlyContent = Trx("planned-feature-only")
                .Replace("<Property Name=\"Feature\" Value=\"FEAT-01\"/>",
                    "<Property Name=\"Feature\" Value=\"FEAT-06\"/>", StringComparison.Ordinal)
                .Replace("<Property Name=\"Requirement\" Value=\"FEAT-01-002\"/>", "", StringComparison.Ordinal);
            File.WriteAllText(featureOnlyTrx, featureOnlyContent);
            var featureOnlyReport = Path.Combine(directory, "planned-feature-only.json");
            var featureOnlyImport = Run("evidence", "test", "import", featureOnlyTrx, "--root", directory,
                "--validation-target", "portable", "--output", featureOnlyReport);
            Assert.True(featureOnlyImport.ExitCode == 0, featureOnlyImport.Error);
            var featureOnlyMatrix = Run("evidence", "matrix", directory, "--automated", featureOnlyReport,
                "--output", Path.Combine(directory, "planned-feature-only-matrix.json"));
            Assert.True(featureOnlyMatrix.ExitCode == 0, featureOnlyMatrix.Error);

            File.WriteAllText(featureOnlyTrx, featureOnlyContent.Replace("FEAT-06", "FEAT-99", StringComparison.Ordinal));
            var unknownFeature = Run("evidence", "test", "import", featureOnlyTrx, "--root", directory,
                "--validation-target", "portable", "--output", Path.Combine(directory, "unknown-feature.json"));
            Assert.Equal(1, unknownFeature.ExitCode);
            Assert.Contains("unknown feature 'FEAT-99'", unknownFeature.Error);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Targeted_imports_and_matrix_are_report_only_and_preserve_inputs()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-matrix-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            Assert.Equal(0, RepositoryInitializer.Run(directory, new("core", RepositoryBundle.Version)));
            var targets = Path.Combine(directory, "docs/validation-targets.md");
            File.AppendAllText(targets, "| azure | Azure validation | Access |\n");
            var feature = Path.Combine(directory, "docs/Requirements/FEAT-01-Evidence.md");
            File.WriteAllText(feature, """
                # FEAT-01: Evidence
                ## Status
                **PARTIAL**
                ## Capability
                Evidence
                ## Context
                Evidence
                ## Requirements
                ### FEAT-01-002 - Results
                **Acceptance:** Results
                **Security:** Safe
                ## Metrics Impact
                **Instruments:** none - fixture
                ## Verification
                Tests
                ## Diagrams
                None
                """);
            File.WriteAllText(Path.Combine(directory, "check.sh"), "#!/bin/sh\n");
            File.WriteAllText(Path.Combine(directory, "manual.md"), "Check");
            File.WriteAllText(Path.Combine(directory, "manual checklist.md"), "Check again");
            var ledger = Path.Combine(directory, "docs/validation-gaps.md");
            File.WriteAllText(ledger, """
                | Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
                | --- | --- | --- | --- | --- | --- | --- |
                | FEAT-01-002 | portable automated | [check](check.sh) | Team | `portable` | | |
                | FEAT-01-002 | manual | [manual](manual.md) | Team | `azure` | | |
                | FEAT-01-002 | manual | `manual checklist.md` | Team | `azure` | | |
                """);
            var source = Path.Combine(directory, "source.cs");
            File.WriteAllText(source, "internal class NotATest { }");
            var first = Path.Combine(directory, "first.trx");
            var second = Path.Combine(directory, "second.trx");
            File.WriteAllText(first, Trx("first"));
            File.WriteAllText(second, Trx("second").Replace("outcome=\"Passed\"", "outcome=\"Failed\"", StringComparison.Ordinal));
            var report = Path.Combine(directory, "evidence.json");
            Assert.Equal(0, Run("evidence", "test", "import", first, "--root", directory,
                "--validation-target", "portable", "--output", report).ExitCode);
            var secondImport = Run("evidence", "test", "import", second, "--root", directory,
                "--validation-target", "azure", "--input", report, "--output", report);
            Assert.True(secondImport.ExitCode == 0, secondImport.Error);
            var manual = Path.Combine(directory, "manual.json");
            File.WriteAllText(manual, """
                {"schemaVersion":1,"observations":[{"id":"manual-1","requirement":"FEAT-01-002",
                "validationTarget":"azure","procedure":"manual.md","procedureVersion":"1",
                "operator":"Tester","timestamp":"2026-01-01T12:00:00Z","artifact":"build-1","outcome":"Passed"}]}
                """);
            var matrix = Path.Combine(directory, "matrix.json");
            var result = Run("evidence", "matrix", directory, "--automated", report,
                "--manual", manual, "--output", matrix);
            Assert.Equal(0, result.ExitCode);
            using var json = JsonDocument.Parse(File.ReadAllText(matrix));
            var cells = json.RootElement.GetProperty("cells").EnumerateArray().ToArray();
            Assert.Equal("NotObserved", cells.Single(cell => cell.GetProperty("validationTarget").GetString() == "portable").GetProperty("status").GetString());
            Assert.Equal("Mixed", cells.Single(cell => cell.GetProperty("validationTarget").GetString() == "azure").GetProperty("status").GetString());
            foreach (var input in new[] { targets, ledger, feature, report, manual, source,
                Path.Combine(directory, "check.sh"), Path.Combine(directory, "manual.md"),
                Path.Combine(directory, "manual checklist.md") })
            {
                var before = File.ReadAllText(input);
                var collision = Run("evidence", "matrix", directory, "--automated", report,
                    "--manual", manual, "--output", input);
                Assert.Equal(1, collision.ExitCode);
                Assert.Equal(before, File.ReadAllText(input));
            }
            foreach (var input in new[] { targets, Path.Combine(directory, ".mauve-governance/manifest.json") })
            {
                var before = File.ReadAllText(input);
                var collision = Run("evidence", "test", "import", first, "--root", directory,
                    "--validation-target", "portable", "--output", input);
                Assert.Equal(2, collision.ExitCode);
                Assert.Equal(before, File.ReadAllText(input));
            }
            if (!OperatingSystem.IsWindows())
            {
                var link = Path.Combine(directory, "linked-docs");
                Directory.CreateSymbolicLink(link, Path.Combine(directory, "docs"));
                var before = File.ReadAllText(targets);
                Assert.Equal(1, Run("evidence", "matrix", directory, "--automated", report,
                    "--output", Path.Combine(link, "validation-targets.md")).ExitCode);
                Assert.Equal(before, File.ReadAllText(targets));
                Assert.Equal(1, Run("evidence", "test", "import", first, "--root", directory,
                    "--validation-target", "portable", "--output", Path.Combine(link, "validation-targets.md")).ExitCode);
                Assert.Equal(before, File.ReadAllText(targets));
            }
            var legacy = Path.Combine(directory, "legacy.json");
            Mauve.Governance.TestResults.TrxEvidence.Save(
                new Mauve.Governance.TestResults.EvidenceReport(2, [], [], [], []), legacy);
            Assert.Equal(1, Run("evidence", "matrix", directory, "--automated", legacy, "--output", matrix).ExitCode);
            Assert.Equal(1, Run("evidence", "test", "import", first, "--root", directory,
                "--validation-target", "portable", "--input", legacy, "--output", matrix).ExitCode);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-001")]
    [Trait("Requirement", "FEAT-10-003")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Requirement_targets_control_ledger_defaults_and_shared_test_matrix_cells()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-requirement-targets-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try
        {
            Assert.Equal(0, RepositoryInitializer.Run(directory, new("core", RepositoryBundle.Version)));
            File.AppendAllText(Path.Combine(directory, "docs/validation-targets.md"),
                "| azure | Azure validation | Access |\n| aws | AWS validation | Access |\n");
            File.WriteAllText(Path.Combine(directory, "docs/Requirements/FEAT-01-Evidence.md"), """
                # FEAT-01: Evidence
                ## Status
                **PARTIAL**
                ## Capability
                Evidence
                ## Context
                Evidence
                ## Requirements
                ### FEAT-01-001 - Azure
                **Validation targets:** `azure`
                **Acceptance:** Results
                **Security:** Safe
                ### FEAT-01-002 - Portable
                **Validation targets:** `portable`
                **Acceptance:** Results
                **Security:** Safe
                ## Metrics Impact
                **Instruments:** none - fixture
                ## Verification
                Tests
                ## Diagrams
                None
                """);
            var source = Path.Combine(directory, "test.cs");
            const string testSource = """
                using Xunit;
                namespace App;
                class Tests {
                    [Fact] [Trait("Feature", "FEAT-01")]
                    [Trait("Requirement", "FEAT-01-001")]
                    [Trait("Requirement", "FEAT-01-002")]
                    void Works() {}
                }
                """;
            File.WriteAllText(source, testSource);
            var ledger = Path.Combine(directory, "docs/validation-gaps.md");
            const string ledgerContent = """
                | Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
                | --- | --- | --- | --- | --- | --- | --- |
                | FEAT-01-001 | portable automated | `App.Tests.Works` | Team | | | |
                | FEAT-01-002 | portable automated | `App.Tests.Works` | Team | | | |
                """;
            File.WriteAllText(ledger, ledgerContent);
            var valid = Run("repo", "validate", directory);
            Assert.True(valid.ExitCode == 0, valid.Error);
            File.WriteAllText(ledger, ledgerContent.Replace("| Team | | | |", "| Team | `portable` | | |", StringComparison.Ordinal));
            Assert.Equal(1, Run("repo", "validate", directory).ExitCode);
            File.WriteAllText(ledger, ledgerContent);
            File.WriteAllText(source, testSource.Replace("FEAT-01-002", "FEAT-01-999", StringComparison.Ordinal));
            Assert.Equal(1, Run("repo", "validate", directory).ExitCode);
            File.WriteAllText(source, testSource);

            var trx = Path.Combine(directory, "run.trx");
            File.WriteAllText(trx, """
                <TestRun name="Mauve Governance test run" id="run"><TestDefinitions>
                <UnitTest id="test" name="App.Tests.Works"><Properties>
                <Property Name="Feature" Value="FEAT-01"/>
                <Property Name="Requirement" Value="FEAT-01-001"/>
                <Property Name="Requirement" Value="FEAT-01-002"/>
                </Properties><TestMethod className="App.Tests.Works"/></UnitTest>
                </TestDefinitions><Results><UnitTestResult testId="test"
                testName="App.Tests.Works" outcome="Passed"/></Results></TestRun>
                """);
            var report = Path.Combine(directory, "report.json");
            var import = Run("evidence", "test", "import", trx, "--root", directory,
                "--validation-target", "portable", "--output", report);
            Assert.True(import.ExitCode == 0, import.Error);
            var matrix = Path.Combine(directory, "matrix.json");
            var result = Run("evidence", "matrix", directory, "--automated", report, "--output", matrix);
            Assert.True(result.ExitCode == 0, result.Error);
            using var json = JsonDocument.Parse(File.ReadAllText(matrix));
            var cells = json.RootElement.GetProperty("cells").EnumerateArray().ToArray();
            Assert.Equal(2, cells.Length);
            var azure = cells.Single(cell => cell.GetProperty("requirement").GetString() == "FEAT-01-001");
            var portable = cells.Single(cell => cell.GetProperty("requirement").GetString() == "FEAT-01-002");
            Assert.Equal("azure", azure.GetProperty("validationTarget").GetString());
            Assert.Equal("NotObserved", azure.GetProperty("status").GetString());
            Assert.Equal("portable", portable.GetProperty("validationTarget").GetString());
            Assert.Equal("Passed", portable.GetProperty("status").GetString());
            var aws = json.RootElement.GetProperty("features").EnumerateArray()
                .Single(item => item.GetProperty("validationTarget").GetString() == "aws");
            Assert.Equal("NotObserved", aws.GetProperty("status").GetString());
            var rejected = Run("evidence", "matrix", directory, "--automated", report,
                "--output", matrix, "--verify");
            Assert.Equal(1, rejected.ExitCode);
            Assert.Contains("NotObserved", rejected.Error);
            Assert.True(File.Exists(matrix));

            var targetFile = Path.Combine(directory, "docs/validation-targets.md");
            File.WriteAllText(targetFile, File.ReadAllText(targetFile)
                .Replace("| aws | AWS validation | Access |\n", "", StringComparison.Ordinal));
            File.AppendAllText(ledger, "\n| FEAT-01-001 | waived | | Team | `azure` | | " +
                "approver: Lead; reason: Fixture limitation; expiry: 9999-12-31 |\n");
            var verified = Run("evidence", "matrix", directory, "--automated", report,
                "--output", matrix, "--verify");
            Assert.True(verified.ExitCode == 0, verified.Error);
            using var verifiedJson = JsonDocument.Parse(File.ReadAllText(matrix));
            Assert.Equal("Waived", verifiedJson.RootElement.GetProperty("cells").EnumerateArray()
                .Single(cell => cell.GetProperty("requirement").GetString() == "FEAT-01-001")
                .GetProperty("status").GetString());
            File.AppendAllText(source, """

                #if EXTRA_TESTS
                class ExtraTests {
                    [Fact] [Trait("Feature", "FEAT-01")]
                    [Trait("Requirement", "FEAT-01-002")]
                    void Extra() {}
                }
                #endif
                """);
            var conditional = Run("evidence", "matrix", directory, "--automated", report,
                "--output", matrix, "--verify", "--define", "EXTRA_TESTS");
            Assert.Equal(1, conditional.ExitCode);
            Assert.Contains("Incomplete", conditional.Error);
            Assert.True(Run("evidence", "matrix", directory, "--automated", report,
                "--output", matrix, "--verify").ExitCode == 0);
            Assert.Equal(1, Run("evidence", "matrix", directory, "--automated", report,
                "--output", matrix, "--language-version", "invalid").ExitCode);
            File.AppendAllText(ledger, "| FEAT-01-002 | waived | | Team | `portable` | | " +
                "approver: Lead; reason: Fixture limitation; expiry: 9999-12-31 |\n");
            var failedTrx = Path.Combine(directory, "failed.trx");
            File.WriteAllText(failedTrx, File.ReadAllText(trx)
                .Replace("id=\"run\"", "id=\"failed\"", StringComparison.Ordinal)
                .Replace("outcome=\"Passed\"", "outcome=\"Failed\"", StringComparison.Ordinal));
            var failedImport = Run("evidence", "test", "import", failedTrx, "--root", directory,
                "--validation-target", "portable", "--input", report, "--output", report);
            Assert.True(failedImport.ExitCode == 0, failedImport.Error);
            var failed = Run("evidence", "matrix", directory, "--automated", report,
                "--output", matrix, "--verify");
            Assert.Equal(1, failed.ExitCode);
            Assert.Contains("Mixed", failed.Error);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string Trx(string id) =>
        $"<TestRun name=\"Mauve Governance test run\" id=\"{id}\"><TestDefinitions><UnitTest id=\"test\" name=\"test\"><Properties>" +
        "<Property Name=\"Feature\" Value=\"FEAT-01\"/>" +
        "<Property Name=\"Requirement\" Value=\"FEAT-01-002\"/>" +
        "</Properties><TestMethod className=\"App.Tests.Test\"/></UnitTest></TestDefinitions><Results>" +
        "<UnitTestResult testId=\"test\" testName=\"test\" outcome=\"Passed\"/></Results></TestRun>";

    private static void WriteValidationReportRepository(string directory)
    {
        Assert.Equal(0, RepositoryInitializer.Run(directory,
            new("core-requirements", RepositoryBundle.Version)));
        File.AppendAllText(Path.Combine(directory, "docs/validation-targets.md"),
            "| azure | Azure validation | Access |\n");
        File.WriteAllText(Path.Combine(directory, "docs/Requirements/FEAT-01-Active.md"), """
            # FEAT-01: Active
            ## Status
            **PARTIAL**
            **Validation targets:** `portable`
            ## Capability
            Active capability
            ## Context
            Active context
            ## Requirements
            ### FEAT-01-001 - Manual
            **Acceptance:** A valid report is printed.
            **Security:** Report inputs are validated.
            ### FEAT-01-002 - Waived
            **Acceptance:** Waivers are counted.
            **Security:** Waivers remain explicit.
            ## Metrics Impact
            **Instruments:** none - fixture
            ## Verification
            Tests
            ## Diagrams
            None
            """);
        File.WriteAllText(Path.Combine(directory, "docs/Requirements/Planned/FEAT-05-Future.md"), """
            # FEAT-05: Future
            ## Status
            **PLANNED**
            ## Capability
            Future capability
            ## Context
            Future context
            ## Requirements
            ### FEAT-05-001 - Future requirement
            **Acceptance:** The future requirement is explicit.
            **Security:** The future requirement is safe.
            ## Metrics Impact
            **Instruments:** none - fixture
            ## Verification
            Tests
            ## Diagrams
            None
            """);
        File.WriteAllText(Path.Combine(directory, "manual.md"), "Manual procedure.");
        File.WriteAllText(Path.Combine(directory, "docs/validation-gaps.md"), """
            | Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
            | --- | --- | --- | --- | --- | --- | --- |
            | FEAT-01-001 | manual | [procedure](manual.md) | Team | `portable` | | |
            | FEAT-01-002 | waived | | Team | `portable` | | approver: Lead; reason: Fixture limitation; expiry: 9999-12-31 |
            """);
    }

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

    internal static (int ExitCode, string Output, string Error) Run(params string[] arguments)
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
