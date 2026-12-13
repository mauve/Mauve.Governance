using System.Text;
using Mauve.Governance.Templates;
using Mauve.Governance.Tool;

namespace Mauve.Governance.TestResults.Tests;

public sealed class CustomizationTests
{
    [Theory]
    [InlineData("a\nb\nc\n", "a\nlocal\nc\n", "a\nb\nupstream\n", "a\nlocal\nupstream\n")]
    [InlineData("a\nb\nc\n", "a\nc\n", "a\nb\nchanged\n", "a\nchanged\n")]
    [InlineData("a\nb\n", "local\na\nb\n", "a\nb\nupstream\n", "local\na\nb\nupstream\n")]
    [InlineData("a\n", "local\n", "upstream\n", null)]
    [InlineData("a\n", "insert\na\n", "other\na\n", null)]
    [InlineData("a\nb\n", "a\n", "a\nchanged\n", null)]
    [InlineData("a\r\nb", "local\r\nb", "a\r\nchanged", "local\r\nchanged")]
    [InlineData("a\nb\n", "same\nb\n", "same\nb\n", "same\nb\n")]
    [InlineData("", "local", "", "local")]
    [InlineData("a\n", "a\n", "", "")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Merge_preserves_disjoint_edits_and_rejects_ambiguous_edits(
        string baseline, string local, string upstream, string? expected) =>
        Assert.Equal(expected, TemplateMerge.Merge(baseline, local, upstream));

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Expensive_merge_becomes_an_explicit_conflict()
    {
        var baseline = string.Concat(Enumerable.Repeat("a\n", 2100));
        Assert.Null(TemplateMerge.Merge(baseline, "local\n" + baseline, baseline + "upstream\n"));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Scaffold_edits_are_immediately_valid_and_managed_assets_are_preserved(string profile)
    {
        using var repo = new CustomizationRepository();
        repo.Init(profile);
        File.AppendAllText(repo.File(".editorconfig"), "\n[*.json]\nindent_size = 2\n");
        File.AppendAllText(repo.File("style-guide.md"), "\n## Local style\n\nUse domain names.\n");
        var before = repo.Snapshot();
        Assert.Equal(0, RepositoryValidator.Run(repo.Root));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new(Check: true)));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new()));
        Assert.Equal(before, repo.Snapshot());
        var manifest = OwnershipManifestStore.Load(repo.File(OwnershipManifestStore.ManifestPath));
        Assert.DoesNotContain(manifest.Files, entry => entry.Path == ".editorconfig");
        Assert.Contains(manifest.Files, entry => entry.Path == ".globalconfig");
        Assert.Equal(RepositoryBundle.ManagedTemplates[".globalconfig"],
            File.ReadAllText(repo.File(".globalconfig")));
        File.AppendAllText(repo.File("AGENTS.md"), "\nlocal\n");
        Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(repo.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Editorconfig_edits_survive_updates_while_globalconfig_remains_managed()
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        var editorConfig = repo.File(".editorconfig");
        File.AppendAllText(editorConfig, "\n[*.json]\nindent_size = 2\n");
        var consumerEditorConfig = File.ReadAllText(editorConfig);

        Assert.Equal(0, RepositoryValidator.Run(repo.Root));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new()));
        Assert.Equal(consumerEditorConfig, File.ReadAllText(editorConfig));

        var globalConfig = repo.File(".globalconfig");
        File.AppendAllText(globalConfig, "\n# consumer change\n");
        Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(repo.Root));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new()));
        Assert.Equal(RepositoryBundle.ManagedTemplates[".globalconfig"], File.ReadAllText(globalConfig));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Previous_editorconfig_customization_becomes_a_consumer_scaffold()
    {
        using var repo = new CustomizationRepository();
        var previous = BundleCatalog.History.Single(bundle => bundle.Version == "0.31.2");
        var oldEditorConfig = """
            root = true

            [*]
            charset = utf-8
            end_of_line = lf
            insert_final_newline = true

            [*.cs]
            dotnet_diagnostic.MGTEST001.severity = error
            dotnet_diagnostic.MGTEST002.severity = error
            dotnet_diagnostic.MGTEST003.severity = error
            dotnet_diagnostic.MGTEST004.severity = error
            dotnet_diagnostic.MGLOG001.severity = error
            dotnet_diagnostic.MGLOG002.severity = error
            """;
        const string oldGlobalConfig = """
            # Repository-owned analyzer additions. Governance updates preserve this file.
            # Root and nested .editorconfig settings take precedence over global settings.
            # Do not lower required MGTEST or MGLOG diagnostic severities.
            is_global = true
            """;
        Assert.Equal("4112720DF5DD909B4311A2369BA343791CCFF0EF94A7CAE4D1B44171E3A1447F",
            BundleCatalog.Hash(oldGlobalConfig + "\n"));
        var oldStyleGuide = RepositoryBundle.AllTemplates["style-guide.md"].Replace(
            "The root `.editorconfig` controls formatting and IDE-specific settings; the\n" +
            "managed `.globalconfig` supplies required Governance analyzer severities.\n" +
            "The [installed policy]",
            "The root `.editorconfig` owns formatting and diagnostic severities; the\n" +
            "[installed policy]",
            StringComparison.Ordinal);
        Assert.Equal(previous.Hashes["style-guide.md"], BundleCatalog.Hash(oldStyleGuide));
        var files = previous.Hashes.Where(pair => !previous.FrameworkManagedPaths.Contains(pair.Key, StringComparer.Ordinal))
            .Select(pair => new OwnedFile(pair.Key, pair.Value,
            previous.MergePaths.Contains(pair.Key, StringComparer.Ordinal)
                ? CustomizationRules.BasePath(pair.Key) : null)).ToArray();
        var manifestPath = repo.File(OwnershipManifestStore.ManifestPath);
        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
        File.WriteAllText(manifestPath, OwnershipManifestStore.Serialize(new(previous.SchemaVersion,
            previous.Version, files, "core", previous.ToolVersion)));
        File.WriteAllText(repo.File(".editorconfig"), oldEditorConfig + "\n# VS Code setting\n");
        File.WriteAllText(repo.File(".globalconfig"), oldGlobalConfig + "\n");
        File.WriteAllText(repo.File("style-guide.md"), oldStyleGuide);
        var editorBase = repo.File(CustomizationRules.BasePath(".editorconfig"));
        var styleBase = repo.File(CustomizationRules.BasePath("style-guide.md"));
        Directory.CreateDirectory(Path.GetDirectoryName(editorBase)!);
        File.WriteAllText(editorBase, oldEditorConfig + "\n");
        File.WriteAllText(styleBase, oldStyleGuide);
        var consumerEditorConfig = File.ReadAllText(repo.File(".editorconfig"));

        var trustedManifest = File.ReadAllText(manifestPath);
        var forgedFiles = files.ToArray();
        forgedFiles[0] = forgedFiles[0] with { Sha256 = new string('A', 64) };
        File.WriteAllText(manifestPath, OwnershipManifestStore.Serialize(new(previous.SchemaVersion,
            previous.Version, forgedFiles, "core", previous.ToolVersion)));
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repo.Root, new()));
        File.WriteAllText(manifestPath, trustedManifest);
        var before = repo.Snapshot();
        var error = Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repo.Root, new()));
        Assert.Contains("Unmanaged file at '.globalconfig'", error.Message);
        Assert.Equal(before, repo.Snapshot());
        File.Delete(repo.File(".globalconfig"));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new()));
        var updated = OwnershipManifestStore.Load(manifestPath);
        Assert.DoesNotContain(updated.Files, file => file.Path == ".editorconfig");
        Assert.Contains(updated.Files, file => file.Path == ".globalconfig");
        Assert.Equal(consumerEditorConfig, File.ReadAllText(repo.File(".editorconfig")));
        Assert.Equal(RepositoryBundle.ManagedTemplates[".globalconfig"],
            File.ReadAllText(repo.File(".globalconfig")));
        Assert.False(File.Exists(repo.File(CustomizationRules.BasePath(".editorconfig"))));
        Assert.Equal(0, RepositoryValidator.Run(repo.Root));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("modified")]
    [InlineData("unsafe")]
    [InlineData("unlisted")]
    [InlineData("utf8")]
    [InlineData("large")]
    [InlineData("symlink")]
    [InlineData("binary")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Invalid_bases_fail_without_changing_repository_files(string kind)
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        var path = repo.File(CustomizationRules.BasePath("style-guide.md"));
        if (kind == "missing")
        {
            File.Delete(path);
        }
        else if (kind == "utf8")
        {
            File.WriteAllBytes(path, [0xFF, 0xFE, 0xFF]);
        }
        else if (kind == "large")
        {
            File.WriteAllText(path, new string('a', 1024 * 1024 + 1));
        }
        else if (kind == "modified")
        {
            File.AppendAllText(path, "\nchanged\n");
        }
        else if (kind == "symlink")
        {
            File.Delete(path);
            File.CreateSymbolicLink(path, repo.File("style-guide.md"));
        }
        else if (kind == "binary")
        {
            File.WriteAllText(path, "\0");
        }
        else
        {
            var manifestPath = repo.File(OwnershipManifestStore.ManifestPath);
            var text = File.ReadAllText(manifestPath);
            File.WriteAllText(manifestPath, text.Replace(
                CustomizationRules.BasePath("style-guide.md"), kind == "unsafe" ? "../escape" : "other.base",
                StringComparison.Ordinal));
        }
        var before = repo.Snapshot();
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repo.Root, new()));
        Assert.Equal(before, repo.Snapshot());
    }

    [Theory]
    [InlineData(".editorconfig", "MGTEST001", "none")]
    [InlineData(".globalconfig", "MGLOG001", "warning")]
    [InlineData("src/.editorconfig", "MGTEST002", "unset")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Explicit_diagnostic_weakening_is_rejected(string target, string diagnostic, string severity)
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        Directory.CreateDirectory(Path.GetDirectoryName(repo.File(target))!);
        File.AppendAllText(repo.File(target), $"\n[*.cs]\ndotnet_diagnostic.{diagnostic}.severity = {severity}\n");
        var before = repo.Snapshot();
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repo.Root, new()));
        Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(repo.Root));
        Assert.Equal(before, repo.Snapshot());
    }

    [Theory]
    [InlineData("style-guide.md", "owns governance obligations", "does not own anything")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Customized_targets_retain_required_structural_boundaries(string target, string before, string after)
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        File.WriteAllText(repo.File(target), File.ReadAllText(repo.File(target)).Replace(before, after, StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repo.Root, new()));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Editorconfig_property_names_remain_case_insensitive()
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        var path = repo.File(".editorconfig");
        File.WriteAllText(path,
            "ROOT = true\n[*.cs]\nDOTNET_DIAGNOSTIC.MGTEST001.SEVERITY = ERROR\n");
        Assert.Equal(0, RepositoryValidator.Run(repo.Root));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new(Check: true)));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Editorconfig_with_a_utf8_bom_is_valid_and_preserved()
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        var path = repo.File(".editorconfig");
        File.WriteAllText(path, "\uFEFF" + File.ReadAllText(path), new UTF8Encoding(false));
        var before = repo.Snapshot();
        Assert.Equal(0, RepositoryValidator.Run(repo.Root));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new(Check: true)));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new()));
        Assert.Equal(before, repo.Snapshot());
    }

    [Theory]
    [InlineData("MGTEST001", "none")]
    [InlineData("MGLOG001", "warning")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void A_utf8_bom_cannot_hide_a_first_line_diagnostic_reduction(string diagnostic, string severity)
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        File.WriteAllText(repo.File(".globalconfig"),
            $"\uFEFFdotnet_diagnostic.{diagnostic}.severity = {severity}\nis_global = true\n", new UTF8Encoding(false));
        var before = repo.Snapshot();
        Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(repo.Root));
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repo.Root, new()));
        Assert.Equal(before, repo.Snapshot());
    }

    [Theory]
    [InlineData("end_of_line = lf", "end_of_line = crlf")]
    [InlineData("charset = utf-8", "charset = utf-8-bom")]
    [InlineData("insert_final_newline = true", "insert_final_newline = false")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Formatting_defaults_can_be_customized_without_weakening_governance(string setting, string replacement)
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        var path = repo.File(".editorconfig");
        File.WriteAllText(path, File.ReadAllText(path).Replace(setting, replacement, StringComparison.Ordinal));
        var before = repo.Snapshot();
        Assert.Equal(0, RepositoryValidator.Run(repo.Root));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new(Check: true)));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new()));
        Assert.Equal(before, repo.Snapshot());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Linked_repository_roots_cannot_export_conflicts_into_the_real_repository(bool linkedParent)
    {
        using var repo = new CustomizationRepository();
        using var aliases = new CustomizationRepository();
        repo.Init();
        var link = aliases.File("link");
        Directory.CreateSymbolicLink(link, linkedParent ? Path.GetDirectoryName(repo.Root)! : repo.Root);
        var root = linkedParent ? Path.Combine(link, Path.GetFileName(repo.Root)) : link;
        var output = repo.File("conflicts");
        var before = repo.Snapshot();
        Assert.Throws<InvalidDataException>(() => RepositoryState.OpenEnrolled(root));
        Assert.Throws<InvalidDataException>(() => CustomizationConflicts.Fail(root,
            [new("style-guide.md", "old", "local", "new")], output));
        Assert.False(Directory.Exists(output));
        Assert.Equal(before, repo.Snapshot());
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Manifest_changes_between_authentication_and_planning_are_not_overwritten()
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        var state = RepositoryState.OpenEnrolled(repo.Root);
        var path = repo.File(OwnershipManifestStore.ManifestPath);
        var edited = OwnershipManifestStore.Serialize(state.Manifest! with { Profile = "core-requirements" });
        File.WriteAllText(path, edited);
        var before = repo.Snapshot();
        var plan = RepositoryReconciliation.Plan(state, "core");
        Assert.Throws<InvalidDataException>(() => plan.Reconcile([], false));
        Assert.Equal(edited, File.ReadAllText(path));
        Assert.Equal(before, repo.Snapshot());
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Clean_update_advances_base_and_preserves_local_intent()
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        var upstream = RepositoryBundle.ManagedTemplates["style-guide.md"];
        var baseline = upstream.Replace("Prefer direct, literal code", "Prefer clear code", StringComparison.Ordinal);
        var local = baseline + "\n## Consumer style\n\nUse domain terms.\n";
        var state = repo.PreviousBase("style-guide.md", baseline, local);
        var plan = RepositoryReconciliation.Plan(state, "core");
        Assert.Equal(0, plan.Reconcile([], check: false));
        Assert.Equal(upstream + "\n## Consumer style\n\nUse domain terms.\n", File.ReadAllText(repo.File("style-guide.md")));
        Assert.Equal(upstream, File.ReadAllText(repo.File(CustomizationRules.BasePath("style-guide.md"))));
        Assert.Equal(0, RepositoryValidator.Run(repo.Root));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new(Check: true)));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Conflict_exports_all_inputs_and_applies_only_current_reviewed_resolution()
    {
        using var repo = new CustomizationRepository();
        using var output = new CustomizationRepository();
        repo.Init();
        var upstream = RepositoryBundle.ManagedTemplates["style-guide.md"];
        var baseline = upstream.Replace("Prefer direct, literal code", "Prefer clear code", StringComparison.Ordinal);
        var local = baseline.Replace("Prefer clear code", "Prefer consumer code", StringComparison.Ordinal);
        var state = repo.PreviousBase("style-guide.md", baseline, local);
        File.AppendAllText(repo.File("AGENTS.md"), "\nexact drift awaiting update\n");
        var before = repo.Snapshot();
        var export = Path.Combine(output.Root, "conflicts");
        Assert.Throws<InvalidDataException>(() => RepositoryReconciliation.Plan(state, "core", conflictOutput: export));
        Assert.Equal(before, repo.Snapshot());
        var conflict = new CustomizationConflict("style-guide.md", baseline, local, upstream);
        var directory = Path.Combine(export, conflict.Fingerprint);
        Assert.Equal(baseline, File.ReadAllText(Path.Combine(directory, "base.txt")));
        Assert.Equal(local, File.ReadAllText(Path.Combine(directory, "local.txt")));
        Assert.Equal(upstream, File.ReadAllText(Path.Combine(directory, "upstream.txt")));
        var resolved = Path.Combine(directory, "resolved.txt");
        File.WriteAllText(resolved, upstream + "\n## Local style\n\nUse consumer terms.\n");
        var resolutions = new Dictionary<string, string> { ["style-guide.md"] = resolved };
        File.AppendAllText(repo.File("style-guide.md"), "changed");
        Assert.Throws<InvalidDataException>(() => RepositoryReconciliation.Plan(state, "core", resolutions: resolutions));
        File.WriteAllText(repo.File("style-guide.md"), local);
        var plan = RepositoryReconciliation.Plan(state, "core", resolutions: resolutions);
        Assert.Equal(0, plan.Reconcile([], check: false));
        Assert.Equal(File.ReadAllText(resolved), File.ReadAllText(repo.File("style-guide.md")));
        Assert.Equal(0, RepositoryValidator.Run(repo.Root));
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repo.Root, new(Resolutions: resolutions)));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Legacy_migration_preserves_recoverable_edits_but_never_guesses_old_text()
    {
        using var repo = new CustomizationRepository();
        var previous = BundleCatalog.History.Single(bundle => bundle.Version == "0.28.0");
        var manifestPath = repo.File(OwnershipManifestStore.ManifestPath);
        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
        File.WriteAllText(manifestPath, OwnershipManifestStore.Serialize(new(previous.SchemaVersion, previous.Version,
            previous.Hashes.Select(pair => new OwnedFile(pair.Key, pair.Value)).ToArray(), "core", previous.ToolVersion)));
        File.WriteAllText(repo.File(".editorconfig"), RepositoryBundle.AllTemplates[".editorconfig"] + "\n# Local\n");
        File.WriteAllText(repo.File("style-guide.md"), "modified old style");
        var before = repo.Snapshot();
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repo.Root, new()));
        Assert.Equal(before, repo.Snapshot());
        File.Delete(repo.File("style-guide.md"));
        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new()));
        Assert.EndsWith("# Local\n", File.ReadAllText(repo.File(".editorconfig")));
        Assert.Equal(0, RepositoryValidator.Run(repo.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Exact_managed_drift_is_identified_without_write()
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        var state = RepositoryState.OpenEnrolled(repo.Root);
        File.AppendAllText(repo.File("AGENTS.md"), "\nrepository-specific edit\n");

        var plan = RepositoryReconciliation.Plan(state, "core");

        Assert.Contains(repo.File("AGENTS.md"), plan.DriftedPaths);
        var validationError = Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(repo.Root));
        Assert.Equal(1, validationError.Message.Split("AGENTS.md", StringSplitOptions.None).Length - 1);
        var before = repo.Snapshot();
        var originalOut = Console.Out;
        using var output = new StringWriter();
        try
        {
            Console.SetOut(output);
            Assert.Equal(1, RepositoryUpdater.Run(repo.Root, new(Check: true)));
        }
        finally
        {
            Console.SetOut(originalOut);
        }
        Assert.Contains("Drifted managed paths: AGENTS.md.", output.ToString());
        Assert.Equal(before, repo.Snapshot());
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Historical_editorconfig_drift_is_identified_and_preserved_as_scaffold()
    {
        using var repo = new CustomizationRepository();
        var previous = BundleCatalog.History.Single(bundle => bundle.Version == "0.13.0");
        var manifestPath = repo.File(OwnershipManifestStore.ManifestPath);
        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
        File.WriteAllText(manifestPath, OwnershipManifestStore.Serialize(new(previous.SchemaVersion,
            previous.Version,
            previous.Hashes.Select(pair => new OwnedFile(pair.Key, pair.Value)).ToArray(),
            "core-requirements", previous.ToolVersion)));
        var editorConfig = repo.File(".editorconfig");
        var localEditorConfig = """
            root = true

            [*]
            charset = utf-8

            [*.cs]
            dotnet_diagnostic.MGTEST001.severity = error
            # Repository-specific setting
            indent_size = 2
            """;
        File.WriteAllText(editorConfig, localEditorConfig);

        var beforeCheck = repo.Snapshot();
        var originalOut = Console.Out;
        using var output = new StringWriter();
        try
        {
            Console.SetOut(output);
            Assert.Equal(1, RepositoryUpdater.Run(repo.Root, new(Check: true)));
        }
        finally
        {
            Console.SetOut(originalOut);
        }
        Assert.Contains("Drifted managed paths: .editorconfig.", output.ToString());
        Assert.Equal(beforeCheck, repo.Snapshot());

        Assert.Equal(0, RepositoryUpdater.Run(repo.Root, new()));
        Assert.Equal(localEditorConfig, File.ReadAllText(editorConfig));
        var manifest = OwnershipManifestStore.Load(manifestPath);
        Assert.DoesNotContain(manifest.Files, file => file.Path == ".editorconfig");
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Planning_races_and_write_failures_preserve_previous_contents()
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        var state = RepositoryState.OpenEnrolled(repo.Root);
        File.AppendAllText(repo.File("AGENTS.md"), "\nexact drift\n");
        var plan = RepositoryReconciliation.Plan(state, "core");
        File.AppendAllText(repo.File("style-guide.md"), "\nconcurrent change\n");
        var before = repo.Snapshot();
        Assert.Throws<InvalidDataException>(() => plan.Reconcile([], false));
        Assert.Equal(before, repo.Snapshot());

        var first = repo.File("first.txt");
        File.WriteAllText(first, "old");
        var blocked = repo.File("blocker");
        File.WriteAllText(blocked, "not a directory");
        var impossible = Path.Combine(blocked, "child.txt");
        var transaction = new RepositoryChangePlan(repo.File(OwnershipManifestStore.ManifestPath), "new", false,
            [new(first, "new"), new(impossible, "cannot write")], [])
        {
            Inputs = new Dictionary<string, string?> { [first] = "old", [impossible] = null }
        };
        var failure = Assert.Throws<IOException>(() => transaction.Reconcile([], false));
        Assert.Contains("rolled back", failure.Message);
        Assert.Equal("old", File.ReadAllText(first));
        Assert.Equal("not a directory", File.ReadAllText(blocked));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Restricting_a_previously_customizable_asset_rejects_consumer_changes()
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        const string target = "governance.md";
        var state = RepositoryState.OpenEnrolled(repo.Root);
        var upstream = RepositoryBundle.ManagedTemplates[target];
        var baseline = repo.File(CustomizationRules.BasePath(target));
        File.WriteAllText(baseline, upstream);
        File.AppendAllText(repo.File(target), "\nconsumer customization\n");
        state = state with
        {
            Manifest = state.Manifest! with
            {
                Files = state.Manifest.Files.Select(file => file.Path == target
                    ? file with { BasePath = CustomizationRules.BasePath(target) } : file).ToArray()
            }
        };
        var before = repo.Snapshot();
        Assert.Throws<InvalidDataException>(() => RepositoryReconciliation.Plan(state, "core"));
        Assert.Equal(before, repo.Snapshot());
        File.WriteAllText(repo.File(target), upstream);
        var plan = RepositoryReconciliation.Plan(state, "core");
        Assert.Equal(0, plan.Reconcile([], false));
        Assert.False(File.Exists(baseline));
        Assert.Equal(0, RepositoryValidator.Run(repo.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-004")]
    public void Read_only_checks_reject_artifact_exports_and_deleted_targets()
    {
        using var repo = new CustomizationRepository();
        repo.Init();
        var before = repo.Snapshot();
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repo.Root, new(Check: true, ConflictOutput: repo.File("out"))));
        Assert.Equal(before, repo.Snapshot());
        File.Delete(repo.File("style-guide.md"));
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repo.Root, new()));
    }

    private sealed class CustomizationRepository : IDisposable
    {
        internal string Root { get; } = Path.Combine(Path.GetTempPath(), "governance-customization-" + Guid.NewGuid().ToString("N"));
        internal CustomizationRepository() => Directory.CreateDirectory(Root);
        internal string File(string relative) => Path.Combine(Root, relative);
        internal void Init(string profile = "core") => RepositoryInitializer.Run(Root, new(profile, RepositoryBundle.Version));
        internal string Snapshot() => string.Join("\n", Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal).Select(path => Path.GetRelativePath(Root, path) + ":" +
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.IO.File.ReadAllBytes(path)))));

        internal RepositoryState PreviousBase(string path, string baseline, string local, RepositoryState? state = null)
        {
            state ??= RepositoryState.OpenEnrolled(Root);
            System.IO.File.WriteAllText(File(CustomizationRules.BasePath(path)), baseline, new UTF8Encoding(false));
            System.IO.File.WriteAllText(File(path), local, new UTF8Encoding(false));
            // Exercise the trusted planner with a simulated previously authenticated bundle.
            return state with
            {
                Manifest = state.Manifest! with
                {
                    Files = state.Manifest.Files.Select(file => file.Path == path
                        ? file with { Sha256 = BundleCatalog.Hash(baseline) } : file).ToArray()
                }
            };
        }

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
