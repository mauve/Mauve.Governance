using System.Text.Json;
using System.Collections.Immutable;
using Mauve.Governance.Templates;
using Mauve.Governance.Templates.Generator;
using Mauve.Governance.Tool;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Mauve.Governance.TestResults.Tests;

public sealed class TemplateCatalogTests
{
    [Theory]
    [InlineData("0.30.0", "core", true)]
    [InlineData("0.30.0", "core-requirements", true)]
    [InlineData("0.30.1", "core", true)]
    [InlineData("0.30.1", "core-requirements", true)]
    [InlineData("0.29.0", "core", true)]
    [InlineData("0.29.0", "core-requirements", true)]
    [InlineData("0.22.0", "core", true)]
    [InlineData("0.2.0", "core", false)]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Historical_checkout_ownership_can_exclude_only_the_tool_manifest(
        string version, string profile, bool hasToolManifest)
    {
        var previous = BundleCatalog.History.Single(bundle => bundle.Version == version);
        var mergePaths = previous.MergePaths.ToHashSet(StringComparer.Ordinal);
        var files = previous.Hashes
            .Where(pair => pair.Key != RepositoryBundle.ToolManifestPath)
            .Select(pair => new OwnedFile(pair.Key, pair.Value,
                mergePaths.Contains(pair.Key) ? CustomizationRules.BasePath(pair.Key) : null)).ToArray();
        if (!hasToolManifest)
        {
            files = files.Skip(1).ToArray();
        }
        var manifest = new OwnershipManifest(previous.SchemaVersion, previous.Version,
            files, profile, previous.ToolVersion, "checkout");
        if (hasToolManifest)
        {
            RepositoryBundle.ValidateOwnership(manifest);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => RepositoryBundle.ValidateOwnership(manifest));
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Historical_bundle_ownership_distinguishes_framework_managed_assets()
    {
        var previous = BundleCatalog.History.Single(bundle => bundle.Version == "0.31.2");
        var frameworkManagedPaths = previous.FrameworkManagedPaths.ToHashSet(StringComparer.Ordinal);
        Assert.Contains("docs/governance.md", frameworkManagedPaths);

        var consumerFiles = previous.Hashes
            .Where(pair => !frameworkManagedPaths.Contains(pair.Key))
            .Select(pair => new OwnedFile(pair.Key, pair.Value,
                previous.MergePaths.Contains(pair.Key, StringComparer.Ordinal)
                    ? CustomizationRules.BasePath(pair.Key) : null)).ToArray();
        RepositoryBundle.ValidateOwnership(new OwnershipManifest(previous.SchemaVersion, previous.Version,
            consumerFiles, "core", previous.ToolVersion));

        var checkoutFiles = previous.Hashes.Where(pair => pair.Key != RepositoryBundle.ToolManifestPath)
            .Select(pair => new OwnedFile(pair.Key, pair.Value,
                previous.MergePaths.Contains(pair.Key, StringComparer.Ordinal)
                    ? CustomizationRules.BasePath(pair.Key) : null)).ToArray();
        RepositoryBundle.ValidateOwnership(new OwnershipManifest(previous.SchemaVersion, previous.Version,
            checkoutFiles, "core", previous.ToolVersion, "checkout"));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-003")]
    public void Previous_bundle_migrates_author_agent_without_adopting_unmanaged_files(string profile)
    {
        using var repository = new RepositoryDirectory();
        var previous = BundleCatalog.History.Single(bundle => bundle.Version == "0.21.0");
        var manifest = new OwnershipManifest(previous.SchemaVersion, previous.Version,
            previous.Hashes.Select(pair => new OwnedFile(pair.Key, pair.Value)).ToArray(),
            profile, previous.ToolVersion);
        var manifestPath = Path.Combine(repository.Path, OwnershipManifestStore.ManifestPath);
        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
        var manifestText = OwnershipManifestStore.Serialize(manifest);
        File.WriteAllText(manifestPath, manifestText);
        var agent = Path.Combine(repository.Path, ".github/agents/governance-feature-author.agent.md");
        Directory.CreateDirectory(Path.GetDirectoryName(agent)!);
        File.WriteAllText(agent, "consumer-owned");

        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repository.Path, new()));
        Assert.Equal(manifestText, File.ReadAllText(manifestPath));
        Assert.Equal("consumer-owned", File.ReadAllText(agent));
        File.Delete(agent);
        Assert.Equal(1, RepositoryUpdater.Run(repository.Path, new(Check: true)));
        Assert.Equal(manifestText, File.ReadAllText(manifestPath));
        Assert.False(File.Exists(agent));
        Assert.Equal(0, RepositoryUpdater.Run(repository.Path, new()));
        Assert.True(File.Exists(agent));
        Assert.Equal(profile, OwnershipManifestStore.CurrentProfile(repository.Path));
        Assert.Equal(0, RepositoryUpdater.Run(repository.Path, new(Check: true)));
        Assert.Equal(0, RepositoryValidator.Run(repository.Path));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-004")]
    public void Previous_bundle_migrates_policy_review_without_adopting_unmanaged_files(string profile)
    {
        using var repository = new RepositoryDirectory();
        Assert.Equal(0, RepositoryInitializer.Run(repository.Path, new(profile, RepositoryBundle.Version)));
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
            """ + "\n";
        var oldStyleGuide = RepositoryBundle.AllTemplates["style-guide.md"].Replace(
            "The root `.editorconfig` controls formatting and IDE-specific settings; the\n" +
            "managed `.globalconfig` supplies required Governance analyzer severities.\n" +
            "The [installed policy]",
            "The root `.editorconfig` owns formatting and diagnostic severities; the\n" +
            "[installed policy]", StringComparison.Ordinal);
        foreach (var (target, content) in new[]
        {
            (".editorconfig", oldEditorConfig), ("style-guide.md", oldStyleGuide)
        })
        {
            Assert.Equal(previous.Hashes[target], BundleCatalog.Hash(content));
            File.WriteAllText(Path.Combine(repository.Path, target), content);
            File.WriteAllText(Path.Combine(repository.Path, CustomizationRules.BasePath(target)), content);
        }
        File.Delete(Path.Combine(repository.Path, ".globalconfig"));
        var manifest = new OwnershipManifest(previous.SchemaVersion, previous.Version,
            previous.Hashes.Where(pair => !previous.FrameworkManagedPaths.Contains(pair.Key, StringComparer.Ordinal))
                .Select(pair => new OwnedFile(pair.Key, pair.Value,
                    previous.MergePaths.Contains(pair.Key, StringComparer.Ordinal)
                        ? CustomizationRules.BasePath(pair.Key) : null)).ToArray(),
            profile, previous.ToolVersion);
        var manifestPath = Path.Combine(repository.Path, OwnershipManifestStore.ManifestPath);
        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
        var manifestText = OwnershipManifestStore.Serialize(manifest);
        File.WriteAllText(manifestPath, manifestText);
        var path = Path.Combine(repository.Path,
            ".github/instructions/governance-policy-extensions.instructions.md");
        File.WriteAllText(path, "consumer-owned review");

        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repository.Path, new()));
        Assert.Equal(manifestText, File.ReadAllText(manifestPath));
        Assert.Equal("consumer-owned review", File.ReadAllText(path));
        File.Delete(path);
        Assert.Equal(1, RepositoryUpdater.Run(repository.Path, new(Check: true)));
        Assert.False(File.Exists(path));
        Assert.Equal(0, RepositoryUpdater.Run(repository.Path, new()));
        Assert.True(File.Exists(path));
        Assert.Equal(0, RepositoryValidator.Run(repository.Path));
    }

    [Theory]
    [InlineData("manifest-0.31.3-framework-pre-pr.json", true)]
    [InlineData("manifest-0.31.3-example-pre-pr.json", false)]
    [Trait("Feature", "FEAT-09")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-09-004")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Pre_pr_enrollments_preview_and_migrate_without_adopting_unmanaged_review(
        string fixtureName, bool sourceTool)
    {
        using var repository = new RepositoryDirectory();
        Assert.Equal(0, RepositoryInitializer.Run(repository.Path, new("core", RepositoryBundle.Version)));
        var fixture = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../tests/fixtures", fixtureName));
        var manifestPath = Path.Combine(repository.Path, OwnershipManifestStore.ManifestPath);
        File.Copy(fixture, manifestPath, overwrite: true);
        var oldManifest = OwnershipManifestStore.Load(manifestPath);
        RepositoryBundle.ValidateOwnership(oldManifest);
        const string featureReviewPath = ".github/instructions/governance-feature-documents.instructions.md";
        var oldReviewFixture = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "../../../../../tests/fixtures/feature-review-instructions-0.31.3.md"));
        var oldReview = File.ReadAllText(oldReviewFixture);
        Assert.Equal(Assert.Single(oldManifest.Files, file => file.Path == featureReviewPath).Sha256,
            BundleCatalog.Hash(oldReview));
        var featureReview = Path.Combine(repository.Path, featureReviewPath);
        File.WriteAllText(featureReview, oldReview);
        if (sourceTool)
        {
            File.Delete(Path.Combine(repository.Path, RepositoryBundle.ToolManifestPath));
            var project = Path.Combine(repository.Path, RepositoryBundle.ToolProjectPath);
            Directory.CreateDirectory(Path.GetDirectoryName(project)!);
            File.WriteAllText(project, "<Project />");
        }

        var path = Path.Combine(repository.Path,
            ".github/instructions/governance-policy-extensions.instructions.md");
        File.WriteAllText(path, "consumer-owned review");
        var beforeCollision = Snapshot();
        var collision = Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repository.Path, new()));
        Assert.Contains("Unmanaged file at '.github/instructions/governance-policy-extensions.instructions.md'",
            collision.Message);
        Assert.Equal(beforeCollision, Snapshot());

        File.Delete(path);
        var beforePreview = Snapshot();
        Assert.Equal(1, RepositoryUpdater.Run(repository.Path, new(Check: true)));
        Assert.Equal(beforePreview, Snapshot());
        Assert.Equal(oldReview, File.ReadAllText(featureReview));
        Assert.False(File.Exists(path));
        Assert.Equal(0, RepositoryUpdater.Run(repository.Path, new()));
        Assert.NotEqual(oldReview, RepositoryBundle.ManagedTemplates[featureReviewPath]);
        Assert.Equal(RepositoryBundle.ManagedTemplates[featureReviewPath], File.ReadAllText(featureReview));
        Assert.Equal(RepositoryBundle.ManagedTemplates[
            ".github/instructions/governance-policy-extensions.instructions.md"], File.ReadAllText(path));
        Assert.Equal(0, RepositoryValidator.Run(repository.Path));
        Assert.Equal(0, RepositoryUpdater.Run(repository.Path, new(Check: true)));

        string[] Snapshot() => Directory.EnumerateFiles(repository.Path, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => Path.GetRelativePath(repository.Path, file) + ":" +
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))))
            .ToArray();
    }

    [Fact]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-001")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Templates_assembly_owns_complete_catalog_and_tool_renders_its_own_version()
    {
        var resources = typeof(BundleCatalog).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(BundleCatalog.ResourcePrefix, StringComparison.Ordinal))
            .Select(name => name[BundleCatalog.ResourcePrefix.Length..]).Order(StringComparer.Ordinal);
        Assert.Equal(BundleCatalog.Entries.Select(entry => entry.Path), resources);
        Assert.DoesNotContain(typeof(RepositoryBundle).Assembly.GetManifestResourceNames(),
            name => name.StartsWith(BundleCatalog.ResourcePrefix, StringComparison.Ordinal));
        var templates = BundleCatalog.Load(RepositoryBundle.ToolVersion);
        using var toolManifest = JsonDocument.Parse(templates[".config/dotnet-tools.json"]);
        Assert.Equal(RepositoryBundle.ToolVersion, toolManifest.RootElement.GetProperty("tools")
            .GetProperty("mauve.governance.tool").GetProperty("version").GetString());
        foreach (var entry in BundleCatalog.Entries.Where(entry => !entry.UsesToolVersion))
        {
            Assert.Equal(entry.Sha256, BundleCatalog.Hash(templates[entry.Path]));
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-001")]
    public void Same_bundle_can_update_the_recorded_tool_without_weakening_owned_hash_checks()
    {
        using var repository = new RepositoryDirectory();
        RepositoryInitializer.Run(repository.Path, new("core", RepositoryBundle.Version));
        var oldContent = BundleCatalog.Load("0.0.0");
        var manifest = new OwnershipManifest(3, RepositoryBundle.Version,
            BundleCatalog.Entries.Where(entry => !entry.IsScaffold && !entry.IsFrameworkManaged)
                .Select(entry => new OwnedFile(entry.Path, BundleCatalog.Hash(oldContent[entry.Path]),
                    entry.IsCustomizable ? CustomizationRules.BasePath(entry.Path) : null)).ToArray(),
            "core", "0.0.0");
        var path = Path.Combine(repository.Path, OwnershipManifestStore.ManifestPath);
        File.WriteAllText(path, OwnershipManifestStore.Serialize(manifest));
        var toolPath = Path.Combine(repository.Path, ".config/dotnet-tools.json");
        File.WriteAllText(toolPath, oldContent[".config/dotnet-tools.json"]);

        Assert.Equal(1, RepositoryUpdater.Run(repository.Path, new(Check: true)));
        Assert.Equal("0.0.0", OwnershipManifestStore.Load(path).ToolVersion);
        Assert.Equal(0, RepositoryUpdater.Run(repository.Path, new()));
        var updated = OwnershipManifestStore.Load(path);
        Assert.Equal(RepositoryBundle.Version, updated.BundleVersion);
        Assert.Equal(RepositoryBundle.ToolVersion, updated.ToolVersion);
        Assert.Equal(0, RepositoryValidator.Run(repository.Path));

        File.WriteAllText(path, OwnershipManifestStore.Serialize(updated with { ToolVersion = "0.0.0" }));
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repository.Path, new()));
    }

    [Fact]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-001")]
    [Trait("Requirement", "FEAT-08-003")]
    public void Last_tool_embedded_bundle_migrates_with_its_original_hashes()
    {
        using var repository = new RepositoryDirectory();
        var previous = BundleCatalog.History.Single(bundle => bundle.Version == "0.16.0");
        var manifest = new OwnershipManifest(previous.SchemaVersion, previous.Version,
            previous.Hashes.Select(pair => new OwnedFile(pair.Key, pair.Value)).ToArray(), "core");
        var path = Path.Combine(repository.Path, OwnershipManifestStore.ManifestPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, OwnershipManifestStore.Serialize(manifest));

        Assert.Equal(1, RepositoryUpdater.Run(repository.Path, new(Check: true)));
        Assert.Equal(previous.Version, OwnershipManifestStore.Load(path).BundleVersion);
        Assert.Equal(0, RepositoryUpdater.Run(repository.Path, new()));
        Assert.Equal(RepositoryBundle.Version, OwnershipManifestStore.Load(path).BundleVersion);
        Assert.Equal(0, RepositoryValidator.Run(repository.Path));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-001")]
    public void Versioned_template_bundle_migration_installs_review_without_adopting_unmanaged_files(string profile)
    {
        using var repository = new RepositoryDirectory();
        var previous = BundleCatalog.History.Single(bundle => bundle.Version == "0.17.0");
        Assert.Equal("0.17.0", previous.ToolVersion);
        var manifest = new OwnershipManifest(previous.SchemaVersion, previous.Version,
            previous.Hashes.Select(pair => new OwnedFile(pair.Key, pair.Value)).ToArray(),
            profile, previous.ToolVersion);
        var manifestPath = Path.Combine(repository.Path, OwnershipManifestStore.ManifestPath);
        Directory.CreateDirectory(Path.GetDirectoryName(manifestPath)!);
        var manifestText = OwnershipManifestStore.Serialize(manifest);
        File.WriteAllText(manifestPath, manifestText);
        var instructionPath = Path.Combine(repository.Path,
            ".github/instructions/governance-feature-documents.instructions.md");
        Directory.CreateDirectory(Path.GetDirectoryName(instructionPath)!);
        File.WriteAllText(instructionPath, "consumer review");

        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repository.Path, new()));
        Assert.Equal(manifestText, File.ReadAllText(manifestPath));
        Assert.Equal("consumer review", File.ReadAllText(instructionPath));
        Assert.Equal(2, Directory.EnumerateFiles(repository.Path, "*", SearchOption.AllDirectories).Count());
        File.Delete(instructionPath);

        File.WriteAllText(manifestPath,
            OwnershipManifestStore.Serialize(manifest with { ToolVersion = null }));
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repository.Path, new()));
        File.WriteAllText(manifestPath,
            OwnershipManifestStore.Serialize(manifest with { ToolVersion = "0.0.0" }));
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repository.Path, new()));
        File.WriteAllText(manifestPath, OwnershipManifestStore.Serialize(manifest with
        {
            Files = manifest.Files.Select((file, index) =>
                index == 0 ? file with { Sha256 = new string('A', 64) } : file).ToArray()
        }));
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(repository.Path, new()));
        File.WriteAllText(manifestPath, manifestText);

        Assert.Equal(1, RepositoryUpdater.Run(repository.Path, new(Check: true)));
        Assert.Equal(manifestText, File.ReadAllText(manifestPath));
        Assert.False(File.Exists(instructionPath));
        Assert.Equal(0, RepositoryUpdater.Run(repository.Path, new()));
        Assert.True(File.Exists(instructionPath));
        Assert.Equal(profile, OwnershipManifestStore.CurrentProfile(repository.Path));
        Assert.Equal(0, RepositoryUpdater.Run(repository.Path, new(Check: true)));
        Assert.Equal(0, RepositoryValidator.Run(repository.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-003")]
    public void Enrollment_preview_is_read_only_and_validation_never_creates_scaffolds()
    {
        using var repository = new RepositoryDirectory();
        Assert.Equal(1, RepositoryInitializer.Run(repository.Path,
            new("core", RepositoryBundle.Version, Check: true)));
        Assert.Empty(Directory.EnumerateFileSystemEntries(repository.Path));
        RepositoryInitializer.Run(repository.Path, new("core", RepositoryBundle.Version));
        var scaffold = Path.Combine(repository.Path, "docs/AGENT_INSTRUCTIONS.md");
        File.Delete(scaffold);
        Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(repository.Path));
        Assert.False(File.Exists(scaffold));
        Assert.Equal(1, RepositoryUpdater.Run(repository.Path, new(Check: true)));
        Assert.False(File.Exists(scaffold));
    }

    [Fact]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Generation_is_order_independent_and_tracks_added_and_removed_templates()
    {
        var inputs = Inputs().ToArray();
        var original = TemplateCatalogGenerator.Generate(inputs, "2.0.0");
        Assert.Equal(original, TemplateCatalogGenerator.Generate(inputs.Reverse(), "2.0.0"));
        var changed = TemplateCatalogGenerator.Generate(inputs.Append(
            new("templates/new.md", "new.md", "scaffold", "new content")), "2.0.0");
        Assert.NotEqual(original, changed);
        Assert.Contains("\"new.md\"", changed);
        var frameworkPolicy = TemplateCatalogGenerator.Generate(inputs.Append(
            new("templates/docs/governance.md", "docs/governance.md", "framework-managed", "canonical policy")), "2.0.0");
        Assert.Contains("TemplateCapability.FrameworkManaged", frameworkPolicy);
        Assert.Contains("RetiredPaths = [\"docs/governance.md\"]", frameworkPolicy);
        var removed = TemplateCatalogGenerator.Generate(inputs.Where(input => input.TemplatePath != "old.md"), "2.0.0");
        Assert.DoesNotContain("new(\"old.md\"", removed);
        Assert.Contains("RetiredPaths = [\"old.md\"]", removed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("merge-companion")]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Generation_requires_explicit_supported_capabilities(string? capability) =>
        Assert.Throws<InvalidDataException>(() => TemplateCatalogGenerator.Generate(
            Inputs().Append(new("templates/new.md", "new.md", capability, "text")), "2.0.0"));

    [Fact]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Generation_preserves_schema_three_merge_metadata_and_requires_a_companion_scaffold()
    {
        var history = JsonSerializer.Serialize(new
        {
            SchemaVersion = 3,
            BundleVersion = "1.0.0",
            Profiles = new[] { "core" },
            FileCount = 2,
            Files = new[]
            {
                new { Path = "old.md", Sha256 = new string('A', 64) },
                new { Path = "framework.md", Sha256 = new string('B', 64) }
            },
            ToolVersion = "1.0.0",
            MergePaths = new[] { "old.md" },
            FrameworkManagedPaths = new[] { "framework.md" }
        });
        var inputs = Inputs().Select(input => input.FilePath.StartsWith("history/", StringComparison.Ordinal)
            ? new CatalogInput(input.FilePath, null, null, history)
            : input).ToArray();
        var code = TemplateCatalogGenerator.Generate(inputs, "2.0.0");
        Assert.Contains("MergePaths = [\"old.md\"]", code);
        Assert.Contains("FrameworkManagedPaths = [\"framework.md\"]", code);
        Assert.Throws<InvalidDataException>(() => TemplateCatalogGenerator.Generate(
            inputs.Append(new("templates/.editorconfig", ".editorconfig", "merge-companion", "root=true")), "2.0.0"));
        code = TemplateCatalogGenerator.Generate(inputs
            .Append(new("templates/.editorconfig", ".editorconfig", "merge-companion", "root=true"))
            .Append(new("templates/.globalconfig", ".globalconfig", "scaffold", "is_global=true")), "2.0.0");
        Assert.Contains("TemplateCapability.MergeWithCompanion", code);
        var invalidInputs = inputs.Select(input =>
            new CatalogInput(input.FilePath, input.TemplatePath, input.TemplateKind,
                input.Content.Replace("\"FrameworkManagedPaths\":[\"framework.md\"]",
                    "\"FrameworkManagedPaths\":[\"unowned.md\"]", StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(() => TemplateCatalogGenerator.Generate(invalidInputs, "2.0.0"));
    }

    [Theory]
    [InlineData("../outside.md")]
    [InlineData("/absolute.md")]
    [InlineData("C:/absolute.md")]
    [InlineData("docs\\file.md")]
    [InlineData("docs//file.md")]
    [InlineData(".git/config")]
    [InlineData("docs/\u0001.md")]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Generation_rejects_unsafe_paths(string path)
    {
        Assert.Throws<InvalidDataException>(() => TemplateCatalogGenerator.Generate(
            Inputs().Append(new("templates/input", path, "managed", "content")), "2.0.0"));
    }

    [Theory]
    [InlineData("\"FileCount\":1", "\"FileCount\":2")]
    [InlineData("\"SchemaVersion\":2", "\"SchemaVersion\":3")]
    [InlineData("\"BundleVersion\":\"1.0.0\"", "\"BundleVersion\":\"3.0.0\"")]
    [InlineData("\"Profiles\":[\"core\"]", "\"Profiles\":[\"unknown\"]")]
    [InlineData("\"Path\":\"old.md\"", "\"Path\":\"../unsafe\"")]
    [InlineData("\"Sha256\":\"", "\"Sha256\":\"invalid-")]
    [InlineData("\"FileCount\":1", "\"FileCount\":1,\"FileCount\":1")]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Generation_rejects_malformed_historical_catalogs(string before, string after)
    {
        var inputs = Inputs().Select(input => input.FilePath.StartsWith("history/", StringComparison.Ordinal)
            ? new CatalogInput(input.FilePath, null, null, input.Content.Replace(before, after, StringComparison.Ordinal))
            : input);
        Assert.Throws<InvalidDataException>(() => TemplateCatalogGenerator.Generate(inputs, "2.0.0"));
    }

    [Fact]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Generation_rejects_duplicate_paths_and_historical_versions()
    {
        Assert.Throws<InvalidDataException>(() => TemplateCatalogGenerator.Generate(
            Inputs().Append(new("templates/OLD.md", "OLD.md", "managed", "content")), "2.0.0"));
        var history = Inputs().Single(input => input.FilePath.StartsWith("history/", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => TemplateCatalogGenerator.Generate(
            Inputs().Append(new("history/duplicate.json", null, null, history.Content)), "2.0.0"));
    }

    [Theory]
    [InlineData("\"invalid\"", "2")]
    [InlineData("null", "2")]
    [InlineData("\"1.0.0\"", "1")]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Generation_rejects_invalid_historical_rendering_tool_versions(string toolVersion, string schema)
    {
        var inputs = Inputs().Select(input => input.FilePath.StartsWith("history/", StringComparison.Ordinal)
            ? new CatalogInput(input.FilePath, null, null, input.Content
                .Replace("\"SchemaVersion\":2", $"\"SchemaVersion\":{schema}", StringComparison.Ordinal)
                .Replace("\"FileCount\":1", $"\"ToolVersion\":{toolVersion},\"FileCount\":1", StringComparison.Ordinal))
            : input);
        Assert.Throws<InvalidDataException>(() => TemplateCatalogGenerator.Generate(inputs, "2.0.0"));
    }

    [Theory]
    [InlineData(true, "no placeholder")]
    [InlineData(false, "{{TOOL_VERSION}}")]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Generation_rejects_missing_or_undeclared_tool_version_substitutions(bool required, string content) =>
        Assert.Throws<InvalidDataException>(() => TemplateCatalogGenerator.Generate(
            Inputs().Append(new("templates/tool.json", "tool.json", "managed", content, required)), "2.0.0"));

    [Fact]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-002")]
    public void Incremental_driver_updates_membership_and_reports_invalid_catalogs_as_build_errors()
    {
        var files = Inputs().Select(input => new InputText(input)).ToImmutableArray<AdditionalText>();
        var compilation = CSharpCompilation.Create("Templates");
        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            generators: [new TemplateCatalogGenerator().AsSourceGenerator()],
            additionalTexts: files, optionsProvider: new CatalogOptionsProvider());
        driver = driver.RunGenerators(compilation);
        Assert.Empty(driver.GetRunResult().Diagnostics);
        var original = Assert.Single(driver.GetRunResult().GeneratedTrees).ToString();
        var addition = new InputText(new("templates/addition.md", "addition.md", "managed", "added"));
        driver = driver.AddAdditionalTexts([addition]).RunGenerators(compilation);
        Assert.Contains("\"addition.md\"", Assert.Single(driver.GetRunResult().GeneratedTrees).ToString());
        driver = driver.RemoveAdditionalTexts([addition]).RunGenerators(compilation);
        Assert.Equal(original, Assert.Single(driver.GetRunResult().GeneratedTrees).ToString());
        var unsafeFile = new InputText(new("templates/unsafe", "../unsafe", "managed", "unsafe"));
        driver = driver.AddAdditionalTexts([unsafeFile]).RunGenerators(compilation);
        var error = Assert.Single(driver.GetRunResult().Diagnostics);
        Assert.Equal("MGTPL001", error.Id);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Empty(driver.GetRunResult().GeneratedTrees);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-version")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [Trait("Feature", "FEAT-08")]
    [Trait("Requirement", "FEAT-08-001")]
    public void Tool_rendering_rejects_invalid_package_versions(string version) =>
        Assert.Throws<InvalidDataException>(() => BundleCatalog.Load(version));

    private static IEnumerable<CatalogInput> Inputs()
    {
        yield return new("bundle.json", null, null, """{"Profiles":["core"]}""");
        yield return new("templates/old.md", "old.md", "managed", "old");
        yield return new("templates/current.md", "current.md", "managed", "current");
        yield return new("history/1.0.0.json", null, null,
            JsonSerializer.Serialize(new
            {
                SchemaVersion = 2,
                BundleVersion = "1.0.0",
                Profiles = new[] { "core" },
                FileCount = 1,
                Files = new[] { new { Path = "old.md", Sha256 = new string('A', 64) } }
            }));
    }

    private sealed class RepositoryDirectory : IDisposable
    {
        internal string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "governance-template-tests-" + Guid.NewGuid().ToString("N"));

        internal RepositoryDirectory() => Directory.CreateDirectory(Path);
        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    private sealed class InputText(CatalogInput input) : AdditionalText
    {
        internal CatalogInput Input { get; } = input;
        public override string Path => Input.FilePath;
        public override SourceText GetText(CancellationToken cancellationToken = default) =>
            SourceText.From(Input.Content);
    }

    private sealed class CatalogOptionsProvider : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } =
            new CatalogOptions(new Dictionary<string, string> { ["build_property.GovernanceTemplatesVersion"] = "2.0.0" });
        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new CatalogOptions([]);
        public override AnalyzerConfigOptions GetOptions(AdditionalText text)
        {
            var input = Assert.IsType<InputText>(text).Input;
            return new CatalogOptions(new Dictionary<string, string>
            {
                ["build_metadata.AdditionalFiles.TemplatePath"] = input.TemplatePath ?? "",
                ["build_metadata.AdditionalFiles.TemplateKind"] = input.TemplateKind ?? "",
                ["build_metadata.AdditionalFiles.RequiresToolVersion"] = input.RequiresToolVersion ? "true" : "false"
            });
        }
    }

    private sealed class CatalogOptions(Dictionary<string, string> values) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, out string value) =>
            values.TryGetValue(key, out value!);
    }
}
