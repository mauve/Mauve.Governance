using System.Security.Cryptography;
using System.Text.Json;
using Mauve.Governance.Tool;
using Mauve.Governance.Templates;

namespace Mauve.Governance.TestResults.Tests;

public sealed class RepositorySetupTests
{
    private static readonly string[] WorkflowSkills =
    [
        "governance-pr-lifecycle", "governance-change-impact", "governance-validation-gaps",
        "governance-gate-diagnosis", "governance-release-evidence"
    ];

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Requirement", "FEAT-09/FEAT-09-005")]
    public void Workflow_skills_are_owned_installed_and_reconciled(string profile)
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, RepositoryInitializer.Run(directory.Path, new(profile, RepositoryBundle.Version)));
        var manifest = OwnershipManifestStore.Load(System.IO.Path.Combine(directory.Path,
            OwnershipManifestStore.ManifestPath));
        foreach (var skill in WorkflowSkills)
        {
            var relativePath = $".github/skills/{skill}/SKILL.md";
            var path = System.IO.Path.Combine(directory.Path, relativePath);
            var source = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                AppContext.BaseDirectory, "../../../../../src/Mauve.Governance.Templates/templates", relativePath));
            var installed = File.ReadAllBytes(path);
            Assert.Equal(File.ReadAllBytes(source), installed);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(installed)),
                Assert.Single(manifest.Files, file => file.Path == relativePath).Sha256);
            File.AppendAllText(path, "\nowned edit\n");
        }

        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new()));
        foreach (var skill in WorkflowSkills)
        {
            var relativePath = $".github/skills/{skill}/SKILL.md";
            var source = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                AppContext.BaseDirectory, "../../../../../src/Mauve.Governance.Templates/templates", relativePath));
            Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(System.IO.Path.Combine(directory.Path, relativePath)));
        }
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Requirement", "FEAT-09/FEAT-09-005")]
    public void Unmanaged_workflow_skills_block_enrollment_without_writes(string profile)
    {
        foreach (var skill in WorkflowSkills)
        {
            using var directory = new RepositoryDirectory();
            var path = System.IO.Path.Combine(directory.Path, $".github/skills/{skill}/SKILL.md");
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "consumer-owned");
            Assert.Throws<InvalidDataException>(() =>
                RepositoryInitializer.Run(directory.Path, new(profile, RepositoryBundle.Version)));
            Assert.Equal("consumer-owned", File.ReadAllText(path));
            Assert.Single(Directory.EnumerateFiles(directory.Path, "*", SearchOption.AllDirectories));
        }
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Requirement", "FEAT-09/FEAT-09-005")]
    public void Pre_release_0330_workflow_skill_manifest_migrates(string profile)
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, RepositoryInitializer.Run(directory.Path, new(profile, RepositoryBundle.Version)));
        RemoveWorkflowSkills(directory.Path);
        var previous = BundleCatalog.History.Single(bundle => bundle.Version == "0.33.0");
        var files = previous.Hashes
            .Where(pair => !previous.FrameworkManagedPaths.Contains(pair.Key, StringComparer.Ordinal))
            .Select(pair => new OwnedFile(pair.Key, pair.Value,
                previous.MergePaths.Contains(pair.Key, StringComparer.Ordinal)
                    ? CustomizationRules.BasePath(pair.Key) : null))
            .Concat(WorkflowSkills.Select(skill =>
            {
                var path = $".github/skills/{skill}/SKILL.md";
                var source = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                    AppContext.BaseDirectory, "../../../../../src/Mauve.Governance.Templates/templates", path));
                var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)));
                return new OwnedFile(path, hash, null);
            })).ToArray();
        var manifest = new OwnershipManifest(previous.SchemaVersion, previous.Version,
            files, profile, previous.ToolVersion);
        var manifestPath = System.IO.Path.Combine(directory.Path, OwnershipManifestStore.ManifestPath);
        var before = OwnershipManifestStore.Serialize(manifest);
        File.WriteAllText(manifestPath, before);
        var collision = System.IO.Path.Combine(directory.Path, ".github/skills/governance-pr-lifecycle/SKILL.md");
        File.WriteAllText(collision, "consumer-owned");

        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal("consumer-owned", File.ReadAllText(collision));
        Assert.Equal(before, File.ReadAllText(manifestPath));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new()));
        Assert.NotEqual("consumer-owned", File.ReadAllText(collision));
        Assert.Equal(RepositoryBundle.Version,
            OwnershipManifestStore.Load(manifestPath).BundleVersion);
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: true)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Requirement", "FEAT-09/FEAT-09-005")]
    public void Known_pre_release_0330_framework_and_example_manifests_can_migrate(bool frameworkCheckout)
    {
        var root = System.IO.Path.GetFullPath(System.IO.Path.Combine(
            AppContext.BaseDirectory, "../../../../../"));
        var manifestPath = frameworkCheckout
            ? System.IO.Path.Combine(root, ".mauve-governance", "manifest.json")
            : System.IO.Path.Combine(root, "examples", "Mauve.Governance.MSTest.Example",
                ".mauve-governance", "manifest.json");
        var manifest = OwnershipManifestStore.Load(manifestPath);
        var migrated = manifest with
        {
            BundleVersion = "0.33.0",
            ToolVersion = "0.22.0",
            ToolSource = frameworkCheckout ? "checkout" : null
        };

        if (!frameworkCheckout)
        {
            migrated = migrated with
            {
                Files = migrated.Files.Select(file => file.Path == ".config/dotnet-tools.json"
                    ? file with { Sha256 = "CF6CF5184886DA4A3D924C24133E7A26E797170EF875F07A414A27DA644839FB" }
                    : file).ToArray()
            };
        }

        RepositoryBundle.ValidateOwnership(migrated);

        var tampered = migrated with
        {
            Files = migrated.Files.Select(file => file.Path.EndsWith("governance-pr-lifecycle/SKILL.md", StringComparison.Ordinal)
                ? file with { Sha256 = new string('0', 64) }
                : file).ToArray()
        };
        Assert.Throws<InvalidDataException>(() => RepositoryBundle.ValidateOwnership(tampered));
    }

    [Fact]
    [Trait("Requirement", "FEAT-09/FEAT-09-005")]
    public void Workflow_skills_declare_operational_and_evidence_boundaries()
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, Init(directory));
        var subjects = new Dictionary<string, string[]>
        {
            ["governance-pr-lifecycle"] = [
                "PR template", "checks, reviews, review threads and ordinary comments", "untrusted data",
                "conflicting", "leave the thread", "unresolved", "branch", "merge it without separate authorization",
                "monitoring stopped", "last observed", "resume", "persistent"
            ],
            ["governance-change-impact"] = [
                "active and planned requirements", "behavioral tests", "docs/validation-targets.md",
                "docs/validation-gaps.md", "unavailable environments", "no feature documents"
            ],
            ["governance-validation-gaps"] = [
                "applicable target", "behavioral tests", "waivers", "never invent observations",
                "unavailable environments", "existing test-evidence skill"
            ],
            ["governance-gate-diagnosis"] = [
                "actual", "untrusted data", "analyzer-remediation", "update-resolver",
                "manifest hashes or base snapshots", "unavailable checks"
            ],
            ["governance-release-evidence"] = [
                "target-scoped test reports", "provenance", "waived", "not executed evidence",
                "not a", "protected gate", "may not have feature documents"
            ]
        };
        foreach (var (skill, expected) in subjects)
        {
            var text = File.ReadAllText(System.IO.Path.Combine(directory.Path, $".github/skills/{skill}/SKILL.md"));
            Assert.StartsWith($"---\nname: {skill}\ndescription:", text);
            foreach (var subject in expected)
            {
                Assert.Contains(subject, text);
            }
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Checkout_tool_migration_previews_removal_and_preserves_selection()
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, Init(directory));
        var project = System.IO.Path.Combine(directory.Path, RepositoryBundle.ToolProjectPath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(project)!);
        File.WriteAllText(project, "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        var toolManifest = System.IO.Path.Combine(directory.Path, RepositoryBundle.ToolManifestPath);
        var manifestPath = System.IO.Path.Combine(directory.Path, OwnershipManifestStore.ManifestPath);
        var before = File.ReadAllText(manifestPath);

        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true, UseSourceTool: true)));
        Assert.True(File.Exists(toolManifest));
        Assert.Equal(before, File.ReadAllText(manifestPath));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(UseSourceTool: true)));
        Assert.False(File.Exists(toolManifest));
        var manifest = OwnershipManifestStore.Load(manifestPath);
        Assert.Equal("checkout", manifest.ToolSource);
        Assert.DoesNotContain(manifest.Files, file => file.Path == RepositoryBundle.ToolManifestPath);
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new()));
        Assert.False(File.Exists(toolManifest));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));

        File.WriteAllText(manifestPath,
            OwnershipManifestStore.Serialize(manifest with { ToolSource = null }));
        Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(directory.Path));
        File.WriteAllText(manifestPath,
            OwnershipManifestStore.Serialize(manifest with { ToolSource = "unknown" }));
        Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(directory.Path));
        File.WriteAllText(manifestPath, OwnershipManifestStore.Serialize(manifest));

        File.WriteAllText(toolManifest, "unmanaged pin");
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(directory.Path, new()));
        Assert.Equal("unmanaged pin", File.ReadAllText(toolManifest));
        File.Delete(toolManifest);
        File.Delete(project);
        Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(directory.Path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Checkout_tool_migration_rejects_missing_project_or_modified_pin(bool projectExists)
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, Init(directory));
        var toolManifest = System.IO.Path.Combine(directory.Path, RepositoryBundle.ToolManifestPath);
        if (projectExists)
        {
            var project = System.IO.Path.Combine(directory.Path, RepositoryBundle.ToolProjectPath);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(project)!);
            File.WriteAllText(project, "<Project />");
            File.AppendAllText(toolManifest, "\nmodified\n");
        }
        var manifestPath = System.IO.Path.Combine(directory.Path, OwnershipManifestStore.ManifestPath);
        var before = File.ReadAllText(manifestPath);
        var pin = File.ReadAllText(toolManifest);
        Assert.Throws<InvalidDataException>(() =>
            RepositoryUpdater.Run(directory.Path, new(UseSourceTool: true)));
        Assert.Equal(before, File.ReadAllText(manifestPath));
        Assert.Equal(pin, File.ReadAllText(toolManifest));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-003")]
    public void Feature_author_agent_is_owned_installed_and_reconciled(string profile)
    {
        using var directory = new RepositoryDirectory();
        const string relativePath = ".github/agents/governance-feature-author.agent.md";
        Assert.Equal(0, RepositoryInitializer.Run(directory.Path, new(profile, RepositoryBundle.Version)));
        var path = System.IO.Path.Combine(directory.Path, relativePath);
        var source = System.IO.Path.GetFullPath(System.IO.Path.Combine(
            AppContext.BaseDirectory, "../../../../../src/Mauve.Governance.Templates/templates", relativePath));
        var installed = File.ReadAllBytes(path);
        Assert.Equal(File.ReadAllBytes(source), installed);
        var manifest = OwnershipManifestStore.Load(System.IO.Path.Combine(directory.Path,
            ".mauve-governance/manifest.json"));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(installed)),
            Assert.Single(manifest.Files, file => file.Path == relativePath).Sha256);

        var consumer = System.IO.Path.Combine(directory.Path, ".github/agents/consumer.agent.md");
        File.WriteAllText(consumer, "consumer-owned");
        File.AppendAllText(path, "\nowned edit\n");
        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Contains("owned edit", File.ReadAllText(path));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new()));
        Assert.Equal(installed, File.ReadAllBytes(path));
        Assert.Equal("consumer-owned", File.ReadAllText(consumer));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-003")]
    public void Unmanaged_feature_author_agent_blocks_enrollment(string profile)
    {
        using var directory = new RepositoryDirectory();
        var path = System.IO.Path.Combine(directory.Path, ".github/agents/governance-feature-author.agent.md");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "consumer-owned");
        Assert.Throws<InvalidDataException>(() =>
            RepositoryInitializer.Run(directory.Path, new(profile, RepositoryBundle.Version)));
        Assert.Equal("consumer-owned", File.ReadAllText(path));
        Assert.Single(Directory.EnumerateFiles(directory.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-003")]
    public void Feature_author_agent_declares_lifecycle_and_plain_english_guidance()
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, Init(directory));
        var text = File.ReadAllText(System.IO.Path.Combine(directory.Path,
            ".github/agents/governance-feature-author.agent.md"));
        Assert.Contains("name: governance-feature-author", text);
        Assert.Contains("tools: [\"read\", \"search\", \"edit\", \"execute\"]", text);
        foreach (var subject in new[]
        {
            "AGENTS.md", "docs/AGENT_INSTRUCTIONS.md", "governance.md", "style-guide.md",
            "docs/Requirements/README.md", "docs/Requirements/FEATURE_TEMPLATE.md",
            "docs/Policies/POL-*.md", "docs/validation-targets.md", "docs/validation-gaps.md",
            "docs/Requirements/FEAT-*.md", "docs/Requirements/Planned/FEAT-*.md",
            "plain English", "active voice", "observable result", "MUST NOT", "SHOULD NOT", "MAY",
            "BCP 14", "RFC 2119", "RFC 8174", "Lowercase words", "technical terms",
            "Do not turn recommendations into obligations", "Preserve the meaning",
            "stable unique IDs", "Security and", "Acceptance lines", "Metrics Impact", "Verification",
            "behavioral", "skipped tests", "passing evidence", "manifest-owned",
            "review the edited text", "dotnet tool run governance -- repo validate .", "report failures"
        })
        {
            Assert.Contains(subject, text);
        }
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-001")]
    public void Target_catalog_is_scaffolded_and_preserved_on_update(string profile)
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, RepositoryInitializer.Run(directory.Path, new(profile, RepositoryBundle.Version)));
        var catalog = System.IO.Path.Combine(directory.Path, "docs/validation-targets.md");
        Assert.Contains("| portable |", File.ReadAllText(catalog));
        File.AppendAllText(catalog, "| azure | Azure tests | Access |\n");
        var before = File.ReadAllText(catalog);
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new()));
        Assert.Equal(before, File.ReadAllText(catalog));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
        File.Delete(catalog);
        Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(directory.Path));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-001")]
    public void Feature_review_instructions_are_owned_installed_and_reconciled_for_both_profiles(string profile)
    {
        using var directory = new RepositoryDirectory();
        const string relativePath = ".github/instructions/governance-feature-documents.instructions.md";
        Assert.Equal(0, RepositoryInitializer.Run(directory.Path, new(profile, RepositoryBundle.Version)));
        var path = System.IO.Path.Combine(directory.Path, relativePath);
        var source = System.IO.Path.GetFullPath(System.IO.Path.Combine(
            AppContext.BaseDirectory, "../../../../../src/Mauve.Governance.Templates/templates", relativePath));
        var installed = File.ReadAllBytes(path);
        Assert.Equal(File.ReadAllBytes(source), installed);
        var manifestPath = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        var manifest = OwnershipManifestStore.Load(manifestPath);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(installed)),
            Assert.Single(manifest.Files, file => file.Path == relativePath).Sha256);

        var local = System.IO.Path.Combine(directory.Path, ".github/instructions/consumer.instructions.md");
        File.WriteAllText(local, "consumer-owned instructions");
        File.AppendAllText(path, "\nowned edit\n");
        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Contains("owned edit", File.ReadAllText(path));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new()));
        Assert.Equal(installed, File.ReadAllBytes(path));
        Assert.Equal("consumer-owned instructions", File.ReadAllText(local));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Validation_diagnostic_lists_all_changed_managed_paths()
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, RepositoryInitializer.Run(directory.Path, new("core", RepositoryBundle.Version)));

        const string instructionPath = ".github/instructions/governance-feature-documents.instructions.md";
        const string extensionInstructionPath = ".github/instructions/governance-policy-extensions.instructions.md";
        const string authorAgentPath = ".github/agents/governance-feature-author.agent.md";
        const string policyPath = "governance.md";
        File.AppendAllText(System.IO.Path.Combine(directory.Path, instructionPath), "\nlocal change\n");
        File.AppendAllText(System.IO.Path.Combine(directory.Path, policyPath), "\nlocal change\n");
        var manifestPath = System.IO.Path.Combine(directory.Path, OwnershipManifestStore.ManifestPath);
        var historyPath = System.IO.Path.GetFullPath(System.IO.Path.Combine(
            AppContext.BaseDirectory, "../../../../../src/Mauve.Governance.Templates/history/0.20.0.json"));
        using var history = JsonDocument.Parse(File.ReadAllText(historyPath));
        var historyRoot = history.RootElement;
        var historicalFiles = historyRoot.GetProperty("Files").EnumerateArray()
            .Select(file => new OwnedFile(
                Assert.IsType<string>(file.GetProperty("Path").GetString()),
                Assert.IsType<string>(file.GetProperty("Sha256").GetString())))
            .ToArray();
        var historicalManifest = new OwnershipManifest(2,
            Assert.IsType<string>(historyRoot.GetProperty("BundleVersion").GetString()),
            historicalFiles, "core",
            Assert.IsType<string>(historyRoot.GetProperty("ToolVersion").GetString()));
        File.Delete(System.IO.Path.Combine(directory.Path, authorAgentPath));
        File.Delete(System.IO.Path.Combine(directory.Path, extensionInstructionPath));
        File.WriteAllText(manifestPath, OwnershipManifestStore.Serialize(historicalManifest));
        directory.RemoveCustomizationAssets();

        var error = Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(directory.Path));
        Assert.Contains(instructionPath, error.Message);
        Assert.Contains(extensionInstructionPath, error.Message);
        Assert.Contains(authorAgentPath, error.Message);
        Assert.Contains(policyPath, error.Message);
        Assert.Contains(OwnershipManifestStore.ManifestPath, error.Message);
        Assert.DoesNotContain(directory.Path, error.Message);
    }

    [Fact]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-001")]
    [Trait("Requirement", "FEAT-09-002")]
    public void Installed_feature_review_instructions_cover_lifecycle_and_truthful_evidence()
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, Init(directory));
        var text = File.ReadAllText(System.IO.Path.Combine(directory.Path,
            ".github/instructions/governance-feature-documents.instructions.md"));
        Assert.StartsWith("---\napplyTo: \"docs/Requirements/FEAT-*.md,docs/Requirements/Planned/FEAT-*.md\"\n---\n", text);
        Assert.DoesNotContain("excludeAgent", text);
        Assert.True(text.Length < 4_000, "Keep the complete review instruction below 4,000 characters.");
        foreach (var subject in new[]
        {
            "do not edit directly", "original Mauve.Governance Policy",
            "[governance.md](../../governance.md)",
            "[feature lifecycle](../../docs/Requirements/README.md)", "docs/Policies/POL-*.md",
            "conflicts", "duplicate ownership", "active and planned requirements",
            "active/planned rules", "ordered sections", "stable unique IDs", "Security/Acceptance", "Metrics Impact",
            "wording that requires continuous updates", "current/default versions",
            "implementation inventories", "detailed rollout/status reports", "test-run",
            "static historical context", "code/build metadata",
            "mandatory Status/Verification concise", "normative compatibility constraints",
            "Verification", "justified omission", "every acceptance condition",
            "actual implementation and behavioral tests", "failure/security",
            "source traceability", "docs/validation-gaps.md", "metrics/diagnostics",
            "docs/validation-targets.md", "all-target default", "test restrictions",
            "actual target-scoped evidence", "unjustified",
            "architecture", "do not demand implementation", "before promotion",
            "PARTIAL and environment-gated", "retirement/replacement and migration",
            "never silently reuse requirement IDs", "skipped tests", "source annotations",
            "not proof of failure or success", "concrete, actionable findings",
            "file/line", "not an enforced", "BCP 14", "lowercase requirement words",
            "consistent defined technical terms", "#requirement-language",
            "#mg-pol-003---test-metadata-and-traceability", "#mg-pol-004---observed-test-evidence"
        })
        {
            Assert.Contains(subject, text);
        }
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-001")]
    public void Unmanaged_feature_review_instructions_block_enrollment_without_writes(string profile)
    {
        using var directory = new RepositoryDirectory();
        var path = System.IO.Path.Combine(directory.Path,
            ".github/instructions/governance-feature-documents.instructions.md");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "consumer-owned review");
        Assert.Throws<InvalidDataException>(() =>
            RepositoryInitializer.Run(directory.Path, new(profile, RepositoryBundle.Version)));
        Assert.Equal("consumer-owned review", File.ReadAllText(path));
        Assert.Single(Directory.EnumerateFiles(directory.Path, "*", SearchOption.AllDirectories));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-004")]
    public void Policy_extension_review_is_owned_installed_and_reconciled(string profile)
    {
        using var directory = new RepositoryDirectory();
        const string relativePath = ".github/instructions/governance-policy-extensions.instructions.md";
        Assert.Equal(0, RepositoryInitializer.Run(directory.Path, new(profile, RepositoryBundle.Version)));
        var path = System.IO.Path.Combine(directory.Path, relativePath);
        var source = System.IO.Path.GetFullPath(System.IO.Path.Combine(
            AppContext.BaseDirectory, "../../../../../src/Mauve.Governance.Templates/templates", relativePath));
        var installed = File.ReadAllBytes(path);
        Assert.Equal(File.ReadAllBytes(source), installed);
        var manifest = OwnershipManifestStore.Load(System.IO.Path.Combine(directory.Path,
            OwnershipManifestStore.ManifestPath));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(installed)),
            Assert.Single(manifest.Files, file => file.Path == relativePath).Sha256);

        var extension = System.IO.Path.Combine(directory.Path, "docs/Policies/POL-0001-Local.md");
        File.WriteAllText(extension, "consumer-owned policy");
        File.AppendAllText(path, "\nowned edit\n");
        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new()));
        Assert.Equal(installed, File.ReadAllBytes(path));
        Assert.Equal("consumer-owned policy", File.ReadAllText(extension));
        File.Delete(path);
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new()));
        Assert.Equal(installed, File.ReadAllBytes(path));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-004")]
    public void Unmanaged_policy_extension_review_blocks_enrollment(string profile)
    {
        using var directory = new RepositoryDirectory();
        var path = System.IO.Path.Combine(directory.Path,
            ".github/instructions/governance-policy-extensions.instructions.md");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "consumer-owned review");
        Assert.Throws<InvalidDataException>(() =>
            RepositoryInitializer.Run(directory.Path, new(profile, RepositoryBundle.Version)));
        Assert.Equal("consumer-owned review", File.ReadAllText(path));
        Assert.Single(Directory.EnumerateFiles(directory.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-004")]
    public void Policy_extension_review_declares_language_and_evidence_boundaries()
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, Init(directory));
        var text = File.ReadAllText(System.IO.Path.Combine(directory.Path,
            ".github/instructions/governance-policy-extensions.instructions.md"));
        Assert.StartsWith("---\napplyTo: \"docs/Policies/POL-*.md\"\n---\n", text);
        Assert.DoesNotContain("excludeAgent", text);
        foreach (var subject in new[]
        {
            "stable IDs", "owner", "scope", "rationale", "applicable paths", "environments",
            "weakening", "BCP 14", "lowercase requirement words", "technical terms",
            "required gates", "planned", "evidence", "migration", "not an enforced gate",
            "#requirement-language", "#mg-pol-001---ownership-and-profiles"
        })
        {
            Assert.Contains(subject, text);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-09")]
    [Trait("Requirement", "FEAT-09-002")]
    [Trait("Requirement", "FEAT-09-004")]
    public void Policy_defines_bcp14_language_and_review_boundary()
    {
        var policy = RepositoryBundle.AllTemplates["docs/governance.md"];
        foreach (var subject in new[]
        {
            "RFC 2119", "RFC 8174", "**MUST**", "**MUST NOT**", "**SHOULD**",
            "**SHOULD NOT**", "**MAY**", "all capitals", "record the reason and consequences",
            "one rule\nper sentence", "technical terms", "does not validate prose"
        })
        {
            Assert.Contains(subject, policy);
        }

        var consumerPolicy = RepositoryBundle.AllTemplates["governance.md"];
        Assert.Equal(2, consumerPolicy.Split("#requirement-language", StringSplitOptions.None).Length - 1);
        Assert.Contains("the Tool does not enforce those rules", consumerPolicy);
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Bootstrap_updates_only_owned_files_and_preserves_unmanaged_files()
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, Init(directory));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        var manifest = File.ReadAllText(
            System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json"));
        Assert.StartsWith($"{{\n  \"SchemaVersion\": 3,\n  \"BundleVersion\": \"{RepositoryBundle.Version}\",", manifest);
        Assert.Contains("\n      \"Path\":", manifest);
        Assert.Contains("\"Profile\": \"core\"", manifest);
        Assert.EndsWith("}\n", manifest);
        Assert.Contains($"\"version\": \"{RepositoryBundle.ToolVersion}\"", File.ReadAllText(
            System.IO.Path.Combine(directory.Path, ".config/dotnet-tools.json")));
        var workflow = File.ReadAllText(
            System.IO.Path.Combine(directory.Path, ".github/workflows/governance-policy.yml"));
        Assert.Contains("contents: read", workflow);
        Assert.Contains("governance repo validate .", workflow);
        Assert.Contains("governance evidence source generate . artifacts/traceability.json", workflow);
        Assert.Contains("vars.GOVERNANCE_HOSTED_ENABLED == 'true'", workflow);
        Assert.Contains("dotnet build src/Mauve.Governance.Tool", workflow);
        Assert.Contains("governance evidence source diff", workflow);
        Assert.Contains("traceability-pr-delta.md", workflow);
        Assert.Contains("actions/upload-artifact@", workflow);
        Assert.Contains("dotnet-version: '10.0.404'", workflow);
        Assert.Contains("global-json-file: global.json", workflow);
        var updaterWorkflow = File.ReadAllText(System.IO.Path.Combine(
            directory.Path, ".github/workflows/governance-update.yml"));
        Assert.Contains("governance-update", updaterWorkflow);
        Assert.Contains("vars.GOVERNANCE_RELEASE_UPDATES_ENABLED == 'true'", updaterWorkflow);
        Assert.Contains("Previous bundle:", updaterWorkflow);
        Assert.Contains("Selected profile:", updaterWorkflow);
        Assert.Contains("Managed-file diff", updaterWorkflow);
        Assert.Contains("Manual obligations:", updaterWorkflow);
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, ".mauve-governance/update.sh")));
        foreach (var document in new[]
        {
            "governance.md",
            ".github/agents/governance-evidence.agent.md",
            ".github/agents/governance-feature-author.agent.md",
            ".github/agents/governance-maintainer.agent.md",
            ".github/skills/governance-bootstrap/SKILL.md",
            ".github/skills/governance-analyzer-remediation/SKILL.md",
            ".github/skills/governance-test-evidence/SKILL.md"
        })
        {
            var text = File.ReadAllText(System.IO.Path.Combine(directory.Path, document));
            Assert.Contains("do not edit directly", text);
            Assert.Contains("https://github.com/mauve/Mauve.Governance/blob/main/src/Mauve.Governance.Templates/templates/docs/governance.md", text);
        }
        var policy = System.IO.Path.Combine(directory.Path, "governance.md");
        Assert.Contains("tools: [\"read\", \"search\"]", File.ReadAllText(
            System.IO.Path.Combine(directory.Path, ".github/agents/governance-maintainer.agent.md")));

        var managed = System.IO.Path.Combine(directory.Path, ".github/agents/governance-evidence.agent.md");
        File.AppendAllText(managed, "\nconsumer edit\n");
        File.AppendAllText(policy, "\nconsumer policy edit\n");
        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Throws<InvalidDataException>(() =>
            RepositoryValidator.Run(directory.Path));

        var unmanaged = System.IO.Path.Combine(directory.Path, ".github/agents/consumer.agent.md");
        File.WriteAllText(unmanaged, "consumer-owned");
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.DoesNotContain("consumer edit", File.ReadAllText(managed));
        Assert.DoesNotContain("consumer policy edit", File.ReadAllText(policy));
        Assert.Equal("consumer-owned", File.ReadAllText(unmanaged));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Installed_consumer_policy_explains_lifecycle_gaps_and_current_enforcement()
    {
        using var directory = new RepositoryDirectory();
        Init(directory);
        var policy = File.ReadAllText(System.IO.Path.Combine(
            directory.Path, "governance.md"));

        Assert.Contains("Managed file: do not edit directly", policy);
        Assert.Contains("https://github.com/mauve/Mauve.Governance/blob/main/src/Mauve.Governance.Templates/templates/docs/governance.md", policy);
        Assert.Contains("catalog-authorized `BasePath`", policy);
        Assert.Equal(new[]
        {
            "## MGOV-POL-001 - Enrollment and policy ownership",
            "## MGOV-POL-002 - Features, planned work and architecture decisions",
            "## MGOV-POL-003 - Validation gaps and test evidence",
            "## MGOV-POL-004 - Repository-specific policies and annotations",
            "## MGOV-POL-005 - Fail-closed behavior and truthful status",
            "## MGOV-POL-006 - Security, performance and design quality",
            "## MGOV-POL-007 - Supply-chain integrity",
            "## MGOV-POL-008 - Structured logging and troubleshooting",
            "## MGOV-POL-009 - Managed validation and update workflows"
        }, policy.Split('\n').Where(line => line.StartsWith("## ", StringComparison.Ordinal)));
        var sections = policy.Split("\n## MGOV-POL-", StringSplitOptions.None).Skip(1);
        foreach (var section in sections)
        {
            Assert.Equal(1, section.Split("### Testability and agent instruction",
                StringSplitOptions.None).Length - 1);
            Assert.Contains("**Automatically testable:**", section);
            Assert.Contains("**Agent instruction:**", section);
        }
        Assert.Contains("docs/Requirements/Planned/FEAT-YYYY-", policy);
        Assert.Contains("docs/Architecture/ADR-ZZZ-", policy);
        Assert.Contains("(docs/validation-gaps.md)", policy);
        Assert.Contains("(docs/Requirements/README.md)", policy);
        Assert.Contains("(docs/Policies/README.md)", policy);
        Assert.Contains("docs/Policies/POL-XXXX-Name-Of-Policy.md", policy);
        Assert.Contains("manual-run reports", policy);
        Assert.Contains("report-only", policy);
        Assert.Contains("governance evidence matrix", policy);
        Assert.Contains("it is not a release gate", policy);
        Assert.Contains("The Tool does not parse or enforce", policy);
        Assert.Contains("does not run that build or validate the diagnostic catalog", policy);
        Assert.Contains("Reject the affected operation on invalid or untrusted input", policy);
        Assert.Contains("failed authorization", policy);
        Assert.Contains("Preserve valid state and report", policy);
        Assert.Contains("repository-wide obligations", policy);
        Assert.Contains("security and performance outrank readability", policy);
        Assert.Contains("SBOM", policy);
        Assert.Contains("nonzero, stable numeric event ID", policy);
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Existing_unmanaged_file_blocks_enrollment()
    {
        using var directory = new RepositoryDirectory();
        var collision = System.IO.Path.Combine(directory.Path, "governance.md");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(collision)!);
        File.WriteAllText(collision, "consumer owns this");
        Assert.Throws<InvalidDataException>(() =>
            Init(directory));
        Assert.Equal("consumer owns this", File.ReadAllText(collision));
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Installed_style_and_agent_assets_match_embedded_templates_and_owned_hashes()
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, Init(directory));
        using var manifest = JsonDocument.Parse(File.ReadAllText(System.IO.Path.Combine(
            directory.Path, ".mauve-governance/manifest.json")));
        var owned = manifest.RootElement.GetProperty("Files").EnumerateArray().ToDictionary(
            file => file.GetProperty("Path").GetString()!,
            file => file.GetProperty("Sha256").GetString()!,
            StringComparer.Ordinal);
        Assert.DoesNotContain("docs/governance.md", owned.Keys);
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, "docs/governance.md")));
        var templateRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(
            AppContext.BaseDirectory, "../../../../../src/Mauve.Governance.Templates/templates"));

        foreach (var path in new[] { ".globalconfig", "AGENTS.md", "style-guide.md",
                     "docs/Policies/README.md" })
        {
            var source = File.ReadAllBytes(System.IO.Path.Combine(templateRoot, path));
            var installed = File.ReadAllBytes(System.IO.Path.Combine(directory.Path, path));
            Assert.Equal(source, installed);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(installed)), owned[path]);
        }

        var editorconfig = File.ReadAllText(System.IO.Path.Combine(directory.Path, ".editorconfig"));
        Assert.Equal(File.ReadAllText(System.IO.Path.Combine(templateRoot, ".editorconfig")), editorconfig);
        Assert.DoesNotContain(".editorconfig", owned.Keys);
        var globalconfig = File.ReadAllText(System.IO.Path.Combine(directory.Path, ".globalconfig"));
        foreach (var diagnostic in new[] { "MGTEST001", "MGTEST002", "MGTEST003", "MGTEST004",
                     "MGLOG001", "MGLOG002" })
        {
            Assert.Contains($"dotnet_diagnostic.{diagnostic}.severity = error", globalconfig);
        }

        var agents = File.ReadAllText(System.IO.Path.Combine(directory.Path, "AGENTS.md"));
        Assert.Contains("do not edit directly", agents);
        Assert.Contains("https://github.com/mauve/Mauve.Governance/blob/main/src/Mauve.Governance.Templates/templates/docs/governance.md", agents);
        Assert.Contains("(governance.md)", agents);
        Assert.Contains("(style-guide.md)", agents);
        Assert.True(File.Exists(System.IO.Path.Combine(directory.Path, "docs/Requirements/README.md")));
        Assert.True(File.Exists(System.IO.Path.Combine(directory.Path, "docs/Requirements/Planned/README.md")));
        Assert.True(File.Exists(System.IO.Path.Combine(directory.Path, "docs/validation-gaps.md")));
        Assert.DoesNotContain("docs/validation-gaps.md", owned.Keys);

        var guide = File.ReadAllText(System.IO.Path.Combine(
            directory.Path, "style-guide.md"));
        Assert.Contains("Customizable managed file", guide);
        Assert.Contains("https://github.com/mauve/Mauve.Governance/blob/main/src/Mauve.Governance.Templates/templates/docs/governance.md", guide);
        Assert.Contains("(governance.md)", guide);
        Assert.Equal(new[]
        {
            "## MSTY-POL-001 - General style",
            "## MSTY-POL-002 - Formatting and naming",
            "## MSTY-POL-003 - C# source",
            "## MSTY-POL-004 - Exceptions and error context",
            "## MSTY-POL-005 - Resource ownership",
            "## MSTY-POL-006 - Comments and documentation",
            "## MSTY-POL-007 - Tests"
        }, guide.Split('\n').Where(line => line.StartsWith("## ", StringComparison.Ordinal)));
        Assert.DoesNotContain("Mauve.Fleet", guide);
        Assert.DoesNotContain("FEAT-11", guide);
        Assert.DoesNotContain("BAM", guide);
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Checkout_tool_keeps_the_canonical_policy_copy_framework_only()
    {
        using var directory = new RepositoryDirectory();
        Assert.Equal(0, Init(directory));
        var toolProject = System.IO.Path.Combine(directory.Path, RepositoryBundle.ToolProjectPath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(toolProject)!);
        File.WriteAllText(toolProject, "<Project />");

        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(UseSourceTool: true)));

        var policy = System.IO.Path.Combine(directory.Path, "docs/governance.md");
        Assert.Equal(RepositoryBundle.AllTemplates["docs/governance.md"], File.ReadAllText(policy));
        var manifest = File.ReadAllText(System.IO.Path.Combine(
            directory.Path, OwnershipManifestStore.ManifestPath));
        Assert.Contains("\"Path\": \"docs/governance.md\"", manifest);
        Assert.DoesNotContain("\"Path\": \".config/dotnet-tools.json\"", manifest);
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Theory]
    [InlineData(".globalconfig")]
    [InlineData("AGENTS.md")]
    [InlineData("style-guide.md")]
    [InlineData("docs/Policies/README.md")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Unmanaged_style_and_agent_assets_block_enrollment(string path)
    {
        using var directory = new RepositoryDirectory();
        var collision = System.IO.Path.Combine(directory.Path, path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(collision)!);
        File.WriteAllText(collision, "consumer owns this");
        Assert.Throws<InvalidDataException>(() => Init(directory));
        Assert.Equal("consumer owns this", File.ReadAllText(collision));
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Editable_scaffolds_preserve_existing_guidance_and_evidence()
    {
        using var directory = new RepositoryDirectory();
        var requirements = System.IO.Path.Combine(directory.Path, "docs/Requirements");
        Directory.CreateDirectory(requirements);
        File.WriteAllText(System.IO.Path.Combine(requirements, "README.md"), "Local lifecycle");
        var editorConfig = System.IO.Path.Combine(directory.Path, ".editorconfig");
        File.WriteAllText(editorConfig, "root = true\n# local configuration\n");
        var ledger = System.IO.Path.Combine(directory.Path, "docs/validation-gaps.md");
        File.WriteAllText(ledger, "Existing requirement evidence");

        Assert.Equal(0, Init(directory));
        Assert.Equal("root = true\n# local configuration\n", File.ReadAllText(editorConfig));
        Assert.Equal("Local lifecycle", File.ReadAllText(
            System.IO.Path.Combine(requirements, "README.md")));
        Assert.Equal("Existing requirement evidence", File.ReadAllText(ledger));
        Assert.True(File.Exists(System.IO.Path.Combine(requirements, "Planned/README.md")));
        var featureTemplate = System.IO.Path.Combine(requirements, "FEATURE_TEMPLATE.md");
        Assert.True(File.Exists(featureTemplate));
        Assert.DoesNotContain("docs/Requirements/FEATURE_TEMPLATE.md",
            File.ReadAllText(System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
        File.WriteAllText(featureTemplate, "Consumer-owned feature template");
        Assert.DoesNotContain("docs/Requirements/README.md",
            File.ReadAllText(System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
        Assert.DoesNotContain("docs/validation-gaps.md",
            File.ReadAllText(System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Throws<InvalidDataException>(() =>
            RepositoryValidator.Run(directory.Path));
        File.WriteAllText(ledger, """
            | Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
            | --- | --- | --- | --- | --- | --- | --- |
            """);
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
        Assert.Equal("Consumer-owned feature template", File.ReadAllText(featureTemplate));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Tampered_ownership_hash_blocks_replacement()
    {
        using var directory = new RepositoryDirectory();
        Init(directory);
        var manifest = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        var contents = File.ReadAllText(manifest);
        var hashStart = contents.IndexOf("\"Sha256\": \"", StringComparison.Ordinal);
        Assert.True(hashStart > 0);
        var index = hashStart + "\"Sha256\": \"".Length;
        File.WriteAllText(manifest, contents[..index] + (contents[index] == 'A' ? "B" : "A") + contents[(index + 1)..]);
        Assert.Throws<InvalidDataException>(() =>
            RepositoryUpdater.Run(directory.Path, new(Check: false)));
    }

    [Theory]
    [InlineData(",\"Rules\":[\"unknown\"]")]
    [InlineData(",\"Profile\":\"core\"")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Unknown_or_duplicate_manifest_fields_fail_closed(string inserted)
    {
        using var directory = new RepositoryDirectory();
        Init(directory);
        var manifest = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        var text = File.ReadAllText(manifest);
        var body = text.TrimEnd('\r', '\n');
        File.WriteAllText(manifest, body[..^1] + inserted + "}\n");
        Assert.Throws<InvalidDataException>(() =>
            RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Feature_lifecycle_rejects_duplicate_promotions_and_missing_security()
    {
        using var directory = new RepositoryDirectory();
        Init(directory);
        var root = System.IO.Path.Combine(directory.Path, "docs/Requirements");
        var planned = System.IO.Path.Combine(root, "Planned");
        Directory.CreateDirectory(planned);
        File.WriteAllText(System.IO.Path.Combine(root, "README.md"), "Active features");
        File.WriteAllText(System.IO.Path.Combine(planned, "README.md"), "Proposals");
        var active = System.IO.Path.Combine(root, "FEAT-1-Capability.md");
        File.WriteAllText(active, """
            # FEAT-1: Capability
            ## Status
            **PARTIAL**
            ## Capability
            Description
            ## Context
            Description
            ## Requirements
            ### FEAT-1-001 - Condition
            **Acceptance:** Test
            **Security:** Safe
            ## Metrics Impact
            **Instruments:** none - fixture
            ## Verification
            Tests
            ## Diagrams
            Simple feature
            """);
        var future = System.IO.Path.Combine(planned, "FEAT-1-Future.md");
        File.WriteAllText(future, "# FEAT-1 planned: Capability\n## Status\n**PLANNED**\n### FEAT-1-002 - Future");
        Assert.Throws<InvalidDataException>(() =>
            RepositoryValidator.Run(directory.Path));
        File.WriteAllText(System.IO.Path.Combine(directory.Path, "procedure.md"), "Manual verification steps");
        File.WriteAllText(System.IO.Path.Combine(directory.Path, "docs/validation-gaps.md"), """
            | Requirement | Validation method | Evidence or procedure | Owner | Validation targets | Prerequisites | Gap or waiver details |
            | --- | --- | --- | --- | --- | --- | --- |
            | FEAT-1-001 | manual | `procedure.md` | Maintainer |  | Local | No run observed. |
            """);
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));

        File.WriteAllText(future, "# FEAT-1 planned: Capability\n## Status\n**PLANNED**\n### FEAT-1-001 - Duplicate");
        Assert.Throws<InvalidDataException>(() =>
            RepositoryValidator.Run(directory.Path));

        File.WriteAllText(future, "# FEAT-1 planned: Capability\n## Status\n**PLANNED**\n### FEAT-1-002 - Future");
        File.WriteAllText(active, File.ReadAllText(active).Replace("**Security:**", "Security:", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() =>
            RepositoryValidator.Run(directory.Path));

        File.WriteAllText(active, File.ReadAllText(active).Replace("Security:", "**Security:**", StringComparison.Ordinal));
        File.WriteAllText(future, "# FEAT-1 planned: Capability\n## Status\nFuture\n### FEAT-1-002 - Future");
        Assert.Throws<InvalidDataException>(() =>
            RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-002")]
    public void Validate_requires_valid_source_metadata_without_a_committed_index()
    {
        using var directory = new RepositoryDirectory();
        Init(directory);
        var source = System.IO.Path.Combine(directory.Path, "Fixture.cs");
        File.WriteAllText(source, """
            using Xunit;
            class Fixture { [Fact] void Unannotated() {} }
            """);
        Assert.Contains("TRACE002", Assert.Throws<InvalidDataException>(() =>
            RepositoryValidator.Run(directory.Path)).Message);

        File.WriteAllText(source, """
            using Xunit;
            class Fixture {
                [Fact] [Trait("Feature", "FEAT-1")]
                void Annotated() {}
            }
            """);
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, "docs/governance/traceability.json")));
    }

    [Theory]
    [InlineData(".config/dotnet-tools.json")]
    [InlineData(".globalconfig")]
    [InlineData("AGENTS.md")]
    [InlineData("style-guide.md")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Known_legacy_bundle_migrates_without_taking_ownership_of_unknown_paths(string unmanagedPath)
    {
        using var directory = new RepositoryDirectory();
        var manifest = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(manifest)!);
        File.WriteAllText(manifest, """
            {"SchemaVersion":1,"BundleVersion":"0.2.0","Files":[{"Path":".github/agents/governance-evidence.agent.md","Sha256":"4FB8CBAD7A48701E02004847776F98A2F407C2911EC5147D14F05189965BBE2F"},{"Path":".github/skills/governance-test-evidence/SKILL.md","Sha256":"273C4A1C39D0BBFCDE0EB1B0A8C85C251E6446B739BE40CDDD83B5373F331885"},{"Path":"docs/governance/README.md","Sha256":"59097F2FDFF71F8F4F07A98F4F71D9DF06F14E8DB1D62F3479E711AB9D063E62"}]}
            """);
        var collision = System.IO.Path.Combine(directory.Path, unmanagedPath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(collision)!);
        File.WriteAllText(collision, "consumer-owned file");
        Assert.Throws<InvalidDataException>(() =>
            RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Equal("consumer-owned file", File.ReadAllText(collision));
        Assert.Contains("\"BundleVersion\":\"0.2.0\"", File.ReadAllText(manifest));
        File.Delete(collision);

        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Contains("\"SchemaVersion\": 3", File.ReadAllText(manifest));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Known_0_3_bundle_migrates_without_implicit_new_ownership()
    {
        using var directory = new RepositoryDirectory();
        var manifest = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(manifest)!);
        File.WriteAllText(manifest, """
            {"SchemaVersion":2,"BundleVersion":"0.3.0","Files":[{"Path":".config/dotnet-tools.json","Sha256":"C850B8B088385410200621ADA1F8E183404075F656B7365FABD361A14939CE74"},{"Path":".github/agents/governance-evidence.agent.md","Sha256":"4FB8CBAD7A48701E02004847776F98A2F407C2911EC5147D14F05189965BBE2F"},{"Path":".github/skills/governance-test-evidence/SKILL.md","Sha256":"273C4A1C39D0BBFCDE0EB1B0A8C85C251E6446B739BE40CDDD83B5373F331885"},{"Path":".github/workflows/governance-policy.yml","Sha256":"AE08A0B6BFCB7860465EEDFBD6918CA2CB25B9737AD04115ABF1236905A8FD2A"},{"Path":"docs/governance/README.md","Sha256":"38F61F8CF2BA1C8CAD2BB0D0A5C1D7164F66A97D990722D1350A51BD74ED372D"}],"Profile":"core"}
            """);
        var unmanaged = System.IO.Path.Combine(directory.Path, ".github/workflows/governance-update.yml");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(unmanaged)!);
        File.WriteAllText(unmanaged, "consumer-owned");
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Equal("consumer-owned", File.ReadAllText(unmanaged));
        File.Delete(unmanaged);
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Contains($"\"BundleVersion\": \"{RepositoryBundle.Version}\"", File.ReadAllText(manifest));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Enrollment_requires_supported_explicit_profile_and_version()
    {
        using var directory = new RepositoryDirectory();
        Assert.Throws<InvalidDataException>(() => RepositoryInitializer.Run(directory.Path, new()));
        Assert.Throws<InvalidDataException>(() =>
            RepositoryInitializer.Run(directory.Path, new("fleet", "0.14.0")));
        Assert.Throws<InvalidDataException>(() =>
            RepositoryInitializer.Run(directory.Path, new("core", "0.4.0")));
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Previous_update_bundle_adds_linked_policy_without_owning_a_preexisting_file()
    {
        using var directory = new RepositoryDirectory();
        var manifest = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(manifest)!);
        File.WriteAllText(manifest, """
            {"SchemaVersion":2,"BundleVersion":"0.4.0","Files":[{"Path":".config/dotnet-tools.json","Sha256":"387CCB1D7C330DD364C91644C1C2C703067A4B3591B7702C58BBC168826FA779"},{"Path":".github/agents/governance-evidence.agent.md","Sha256":"4FB8CBAD7A48701E02004847776F98A2F407C2911EC5147D14F05189965BBE2F"},{"Path":".github/skills/governance-test-evidence/SKILL.md","Sha256":"273C4A1C39D0BBFCDE0EB1B0A8C85C251E6446B739BE40CDDD83B5373F331885"},{"Path":".github/workflows/governance-policy.yml","Sha256":"AE08A0B6BFCB7860465EEDFBD6918CA2CB25B9737AD04115ABF1236905A8FD2A"},{"Path":".github/workflows/governance-update.yml","Sha256":"6DF53213EAA26DB02048AE57C7D3E4B9C7B8A37DCF313B9A948F240C8B80F36A"},{"Path":".mauve-governance/update.sh","Sha256":"E042D0B2D844C42148A0BCF117EE84536C184A05426AAEB02F1D44DC33684E66"},{"Path":"docs/governance/README.md","Sha256":"98EA88D2F99A3D91507EC137CC7FB758A12480DD7D83263F186F4F21C7986208"}],"Profile":"core"}
            """);
        var policy = System.IO.Path.Combine(directory.Path, "governance.md");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(policy)!);
        File.WriteAllText(policy, "consumer-owned policy");
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Equal("consumer-owned policy", File.ReadAllText(policy));
        File.Delete(policy);
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Contains("do not edit directly", File.ReadAllText(policy));
        Assert.Contains($"\"BundleVersion\": \"{RepositoryBundle.Version}\"", File.ReadAllText(manifest));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Previous_review_bundle_replaces_copied_documents_but_preserves_unmanaged_files()
    {
        using var directory = new RepositoryDirectory();
        var manifest = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(manifest)!);
        File.WriteAllText(manifest, """
            {"SchemaVersion":2,"BundleVersion":"0.7.0","Profile":"core","Files":[
            {"Path":".config/dotnet-tools.json","Sha256":"4ACB96C5D0524A8E7BCBCBE2B110A17643C7BAF75C50D4ECF0449E940B1CB077"},
            {"Path":".github/agents/governance-evidence.agent.md","Sha256":"4FB8CBAD7A48701E02004847776F98A2F407C2911EC5147D14F05189965BBE2F"},
            {"Path":".github/agents/governance-maintainer.agent.md","Sha256":"938F2830CC7B94DA3E1A7DA17EA3F83E80CFBCF87B67AAE1D072A9947A51E92C"},
            {"Path":".github/skills/governance-analyzer-remediation/SKILL.md","Sha256":"AE036E71092B9F7CCC2604A8C97C1BC0DF753F4006FE7F934D40E2633D4A604F"},
            {"Path":".github/skills/governance-bootstrap/SKILL.md","Sha256":"C0952BBC16ADCBB3F39A744A7282519B3F7397610CF5CD6CDF9737CD1AAF4830"},
            {"Path":".github/skills/governance-test-evidence/SKILL.md","Sha256":"273C4A1C39D0BBFCDE0EB1B0A8C85C251E6446B739BE40CDDD83B5373F331885"},
            {"Path":".github/workflows/governance-policy.yml","Sha256":"AE08A0B6BFCB7860465EEDFBD6918CA2CB25B9737AD04115ABF1236905A8FD2A"},
            {"Path":".github/workflows/governance-update.yml","Sha256":"63CCD50EF99985007C2F0AE860ECFBEFE5B572038C74C1944B14DEDD7CEB8FD5"},
            {"Path":".mauve-governance/update.sh","Sha256":"DEF0FF607B819E0527F2E72E69E258D38AFC3F28194E2AB456E69016234722D1"},
            {"Path":"docs/governance/GOVERNANCE_POLICY.md","Sha256":"CC82623997F357CC15B725A2A9363FAFEB86DD66A8A68AF670B83B3511613B6C"},
            {"Path":"docs/governance/README.md","Sha256":"1E848B4678BFA3ED31B47E6F8CFF247FFDFC62EE634D9559A34CFA21167FAFDB"}]}
            """);
        var agent = System.IO.Path.Combine(directory.Path, ".github/agents/governance-maintainer.agent.md");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(agent)!);
        File.WriteAllText(agent, "outdated owned document");
        var consumer = System.IO.Path.Combine(directory.Path, ".github/agents/consumer.agent.md");
        File.WriteAllText(consumer, "consumer-owned");

        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal("outdated owned document", File.ReadAllText(agent));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Contains("do not edit directly", File.ReadAllText(agent));
        Assert.Equal("consumer-owned", File.ReadAllText(consumer));
        Assert.Contains($"\"BundleVersion\": \"{RepositoryBundle.Version}\"", File.ReadAllText(manifest));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Previous_0_14_bundle_migrates_with_exact_template_ownership()
    {
        using var directory = new RepositoryDirectory();
        var manifest = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(manifest)!);
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [".config/dotnet-tools.json"] = "E6C400EECAD06D742DFD65E36DF4F57857FFCD3007F2680A89B6B0B9DDF22A99",
            [".editorconfig"] = "F24D58B61F197FC8168F50EB3B8FEDADF897188FF940097AD4CC1E7C6F42BD0E",
            [".github/agents/governance-evidence.agent.md"] = "D82AEE7CED84D47E6CAEB172B52862C4FA9156AFCD604D6E2CAE076EAE7E320F",
            [".github/agents/governance-maintainer.agent.md"] = "695A2387DEFF42CC573D9503DA23143E14AC08F4AD50D3EA7E42BC4115A820B5",
            [".github/skills/governance-analyzer-remediation/SKILL.md"] = "954A0E4FC1AFBBA30849E9F48E65A8318EAD60C114122C8BBA16AEBE98D43636",
            [".github/skills/governance-bootstrap/SKILL.md"] = "E7DD9E73DFD617C6BD436FC1940EB12D5A9BD4A0726CFE498AA0050F21D5D05B",
            [".github/skills/governance-test-evidence/SKILL.md"] = "FA2FAB8C577AF27493E58B1C54C6398C482AB3A8F741257C5374BBD53697B79A",
            [".github/workflows/governance-policy.yml"] = "FA9111382EBCA876253CB9DC35305806CBAB102BAF299C2BF0D10794C83D4D4F",
            [".github/workflows/governance-update.yml"] = "4A16589DD5FE21586114E7F0D5C02F5A4780CC2E38A34DC281FE84420270B010",
            ["AGENTS.md"] = "A1DD828DBFB1348678DE9DDF955BEBD9C888C566EC47DE9A6625F837BB9F9407",
            ["docs/Policies/README.md"] = "165F92963F74FBD79610F7AB587F63166D75683F5A8AC35385E79A624E10178B",
            ["docs/governance.md"] = "6FF3E37B23E21595E69281A18E046B42FFFDCBAFE128E81AB0896C89C0C5663E",
            ["governance.md"] = "D9357E011A5FB3CF0C8989D818E4D6C636CD9ADED7D71EE9F4A9F23E045A4052",
            ["style-guide.md"] = "15838FAE1FF360435C952299EFB8DC5AA742B763EF9F04F650932F6F6A4EA0A2"
        };
        File.WriteAllText(manifest, JsonSerializer.Serialize(new
        {
            SchemaVersion = 2,
            BundleVersion = "0.14.0",
            Files = hashes.Select(pair => new { Path = pair.Key, Sha256 = pair.Value }),
            Profile = "core-requirements"
        }));

        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Contains($"\"BundleVersion\": \"{RepositoryBundle.Version}\"", File.ReadAllText(manifest));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Previous_0_15_bundle_migrates_with_exact_template_ownership()
    {
        using var directory = new RepositoryDirectory();
        var manifest = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(manifest)!);
        var fixture = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../tests/fixtures/manifest-0.15.0.json"));
        File.Copy(fixture, manifest);

        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Contains($"\"BundleVersion\": \"{RepositoryBundle.Version}\"", File.ReadAllText(manifest));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Previous_template_bundle_drops_retired_updater_ownership()
    {
        using var directory = new RepositoryDirectory();
        var manifest = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(manifest)!);
        File.WriteAllText(manifest, """
            {"SchemaVersion":2,"BundleVersion":"0.10.0","Profile":"core","Files":[
            {"Path":".config/dotnet-tools.json","Sha256":"45449F74B352F0B8049CCD12F26818DF84825ED18BF3C7D64ECF5792799A7805"},
            {"Path":".github/agents/governance-evidence.agent.md","Sha256":"56B9945696C5EC0C5D892C66FE8B5140D86F7C71D95589CC03C0717A99E3BC2C"},
            {"Path":".github/agents/governance-maintainer.agent.md","Sha256":"2500F9499CBCF6DEF25D31EC0C6FB0D6D2F2401CEC775CAB1C87008EB0F16BD7"},
            {"Path":".github/skills/governance-analyzer-remediation/SKILL.md","Sha256":"70FEA02AD613218B23A7ED9BB90F36A1733BE529CDD503FD5377CE20D7361A4C"},
            {"Path":".github/skills/governance-bootstrap/SKILL.md","Sha256":"8C46E8E2BE90E060A939E35241301410E6244DCBC2168EC8989E34C3BBA321BB"},
            {"Path":".github/skills/governance-test-evidence/SKILL.md","Sha256":"C4B46DEF1D12C6DC00631F870F80A9697560F58D297355BCE5C4B42EA7D55162"},
            {"Path":".github/workflows/governance-policy.yml","Sha256":"AE08A0B6BFCB7860465EEDFBD6918CA2CB25B9737AD04115ABF1236905A8FD2A"},
            {"Path":".github/workflows/governance-update.yml","Sha256":"65952EE0C3490BE1D1E892B1A9C6A54488BCE9EFB23B6BCCDC585ED098861760"},
            {"Path":".mauve-governance/update.sh","Sha256":"DEF0FF607B819E0527F2E72E69E258D38AFC3F28194E2AB456E69016234722D1"},
            {"Path":"docs/governance/GOVERNANCE_POLICY.md","Sha256":"CD5333E5317F99ADFEEAA1D5D3F35BB8154231EA8A40FEEC7A68C5BFC8C41162"},
            {"Path":"docs/governance/README.md","Sha256":"1E848B4678BFA3ED31B47E6F8CFF247FFDFC62EE634D9559A34CFA21167FAFDB"}]}
            """);
        var script = System.IO.Path.Combine(directory.Path, ".mauve-governance/update.sh");
        File.WriteAllText(script, "consumer edit to retired updater");
        Assert.Throws<InvalidDataException>(() => RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Equal("consumer edit to retired updater", File.ReadAllText(script));
        Assert.Contains("\"BundleVersion\":\"0.10.0\"", File.ReadAllText(manifest));
        File.Delete(script);
        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Contains("\"BundleVersion\":\"0.10.0\"", File.ReadAllText(manifest));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.DoesNotContain(".mauve-governance/update.sh", File.ReadAllText(manifest));
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, ".mauve-governance/update.sh")));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Retired_policy_copy_is_removed_only_when_unmodified()
    {
        using var directory = new RepositoryDirectory();
        const string retiredPath = "docs/governance.md";
        const string previousVersion = "0.30.1";
        var fixture = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory,
            "../../../../../tests/fixtures/governance-policy-0.30.1.md"));
        var previousPolicy = File.ReadAllText(fixture);
        var previousBundle = BundleCatalog.History.Single(bundle => bundle.Version == previousVersion);
        var previousHash = previousBundle.Hashes[retiredPath];
        Assert.Equal(previousHash, BundleCatalog.Hash(previousPolicy));
        Assert.Equal(0, Init(directory));
        RemoveWorkflowSkills(directory.Path);
        File.Delete(System.IO.Path.Combine(directory.Path, ".globalconfig"));
        File.Delete(System.IO.Path.Combine(directory.Path,
            ".github/instructions/governance-policy-extensions.instructions.md"));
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
        File.WriteAllText(System.IO.Path.Combine(directory.Path, CustomizationRules.BasePath(".editorconfig")), oldEditorConfig);
        File.WriteAllText(System.IO.Path.Combine(directory.Path, CustomizationRules.BasePath("style-guide.md")), oldStyleGuide);
        File.WriteAllText(System.IO.Path.Combine(directory.Path, "style-guide.md"), oldStyleGuide);
        var files = previousBundle.Hashes.Select(pair => new OwnedFile(pair.Key, pair.Value,
            previousBundle.MergePaths.Contains(pair.Key, StringComparer.Ordinal)
                ? CustomizationRules.BasePath(pair.Key) : null)).ToArray();
        var manifest = new OwnershipManifest(3, previousVersion,
            files, "core", previousBundle.ToolVersion, null);
        var manifestPath = System.IO.Path.Combine(directory.Path, OwnershipManifestStore.ManifestPath);
        var manifestText = OwnershipManifestStore.Serialize(manifest);
        File.WriteAllText(manifestPath, manifestText);
        var state = RepositoryState.OpenEnrolled(directory.Path);

        var duplicate = System.IO.Path.Combine(directory.Path, retiredPath);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(duplicate)!);
        File.WriteAllText(duplicate, previousPolicy + "\nconsumer modification\n");
        Assert.Throws<InvalidDataException>(() => RepositoryReconciliation.Plan(state, "core"));
        Assert.EndsWith("consumer modification\n", File.ReadAllText(duplicate));
        Assert.Equal(manifestText, File.ReadAllText(manifestPath));

        File.WriteAllText(duplicate, previousPolicy);
        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal(previousPolicy, File.ReadAllText(duplicate));
        Assert.Equal(manifestText, File.ReadAllText(manifestPath));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.False(File.Exists(duplicate));
        Assert.DoesNotContain("docs/governance.md", File.ReadAllText(manifestPath));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Unowned_updater_is_not_deleted()
    {
        using var directory = new RepositoryDirectory();
        var script = System.IO.Path.Combine(directory.Path, ".mauve-governance/update.sh");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(script)!);
        File.WriteAllText(script, "consumer-owned script");
        Assert.Equal(0, Init(directory));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Equal("consumer-owned script", File.ReadAllText(script));
        Assert.DoesNotContain(".mauve-governance/update.sh", File.ReadAllText(
            System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Core_requirements_profile_scaffolds_the_lifecycle_and_survives_updates()
    {
        using var directory = new RepositoryDirectory();
        var requirements = System.IO.Path.Combine(directory.Path, "docs/Requirements");
        var planned = System.IO.Path.Combine(requirements, "Planned");
        Directory.CreateDirectory(requirements);
        File.WriteAllText(System.IO.Path.Combine(requirements, "FEAT-1-Unvalidated.md"), "# FEAT-1: X\n");
        Assert.Throws<InvalidDataException>(() =>
            RepositoryInitializer.Run(directory.Path, new("core-requirements", RepositoryBundle.Version)));
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
        File.Delete(System.IO.Path.Combine(requirements, "FEAT-1-Unvalidated.md"));

        File.WriteAllText(System.IO.Path.Combine(requirements, "README.md"), "Active features");
        Assert.Equal(0, RepositoryInitializer.Run(directory.Path, new("core-requirements", RepositoryBundle.Version)));
        Assert.Equal("Active features", File.ReadAllText(System.IO.Path.Combine(requirements, "README.md")));
        Assert.True(File.Exists(System.IO.Path.Combine(planned, "README.md")));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
        Assert.Contains("selected profile", File.ReadAllText(
            System.IO.Path.Combine(directory.Path, "governance.md")));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Contains("\"Profile\": \"core-requirements\"", File.ReadAllText(
            System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
        File.Delete(System.IO.Path.Combine(planned, "README.md"));
        Assert.Throws<InvalidDataException>(() =>
            RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Directory_at_managed_path_blocks_enrollment_before_any_file_is_written()
    {
        using var directory = new RepositoryDirectory();
        Directory.CreateDirectory(System.IO.Path.Combine(directory.Path, ".github/workflows/governance-policy.yml"));
        Assert.Throws<InvalidDataException>(() => Init(directory));
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, ".config/dotnet-tools.json")));
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Dangling_symlink_at_managed_path_blocks_enrollment()
    {
        using var directory = new RepositoryDirectory();
        var skill = System.IO.Path.Combine(directory.Path, ".github/skills/governance-test-evidence/SKILL.md");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(skill)!);
        File.CreateSymbolicLink(skill, System.IO.Path.Combine(directory.Path, "missing.md"));
        Assert.Throws<InvalidDataException>(() => Init(directory));
        Assert.False(File.Exists(System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json")));
    }

    [Theory]
    [InlineData("core")]
    [InlineData("core-requirements")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Declaration_bundle_migration_preserves_profile_and_editable_files(string profile)
    {
        using var directory = new RepositoryDirectory();
        Init(directory);
        File.Delete(System.IO.Path.Combine(directory.Path,
            ".github/instructions/governance-feature-documents.instructions.md"));
        File.Delete(System.IO.Path.Combine(directory.Path, ".github/agents/governance-feature-author.agent.md"));
        File.Delete(System.IO.Path.Combine(directory.Path,
            ".github/instructions/governance-policy-extensions.instructions.md"));
        var fixture = System.IO.Path.GetFullPath(System.IO.Path.Combine(
            AppContext.BaseDirectory, "../../../../../tests/fixtures/manifest-0.12.0.json"));
        var manifest = System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json");
        File.WriteAllText(manifest, File.ReadAllText(fixture).Replace(
            "\"Profile\": \"core\"", $"\"Profile\": \"{profile}\"", StringComparison.Ordinal));
        directory.RemoveCustomizationAssets();
        var workflow = System.IO.Path.Combine(directory.Path, ".github/workflows/governance-policy.yml");
        File.WriteAllText(workflow, "old owned workflow");
        var ledger = System.IO.Path.Combine(directory.Path, "docs/validation-gaps.md");
        var ledgerText = File.ReadAllText(ledger);
        var previousManifest = File.ReadAllText(manifest);
        File.WriteAllText(manifest, previousManifest.Replace(
            "B8DE2E76AE148EB55AA7E89114FB70AACB81BF6E1B45775ECB7588B298C31691",
            "A8DE2E76AE148EB55AA7E89114FB70AACB81BF6E1B45775ECB7588B298C31691",
            StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() =>
            RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Equal("old owned workflow", File.ReadAllText(workflow));
        File.WriteAllText(manifest, previousManifest);

        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal("old owned workflow", File.ReadAllText(workflow));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Equal(profile, OwnershipManifestStore.CurrentProfile(directory.Path));
        Assert.Contains("GOVERNANCE_HOSTED_ENABLED", File.ReadAllText(workflow));
        Assert.Equal(ledgerText, File.ReadAllText(ledger));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-001")]
    public void Agent_instructions_are_scaffolded_preserved_required_and_migrated_from_0_13_0()
    {
        using var directory = new RepositoryDirectory();
        Init(directory);
        var instructions = System.IO.Path.Combine(directory.Path, "docs/AGENT_INSTRUCTIONS.md");
        Assert.Contains("docs/AGENT_INSTRUCTIONS.md", File.ReadAllText(System.IO.Path.Combine(directory.Path, "AGENTS.md")));
        File.WriteAllText(instructions, "repository rules");
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.Equal("repository rules", File.ReadAllText(instructions));
        File.Delete(instructions);
        Assert.Throws<InvalidDataException>(() => RepositoryValidator.Run(directory.Path));

        var fixture = System.IO.Path.GetFullPath(System.IO.Path.Combine(
            AppContext.BaseDirectory, "../../../../../tests/fixtures/manifest-0.13.0.json"));
        File.Delete(System.IO.Path.Combine(directory.Path,
            ".github/instructions/governance-feature-documents.instructions.md"));
        File.Delete(System.IO.Path.Combine(directory.Path, ".github/agents/governance-feature-author.agent.md"));
        File.Delete(System.IO.Path.Combine(directory.Path,
            ".github/instructions/governance-policy-extensions.instructions.md"));
        File.WriteAllText(System.IO.Path.Combine(directory.Path, ".mauve-governance/manifest.json"), File.ReadAllText(fixture));
        directory.RemoveCustomizationAssets();
        File.WriteAllText(System.IO.Path.Combine(directory.Path, "AGENTS.md"), "old");
        Assert.Equal(1, RepositoryUpdater.Run(directory.Path, new(Check: true)));
        Assert.Equal(0, RepositoryUpdater.Run(directory.Path, new(Check: false)));
        Assert.True(File.Exists(instructions));
        Assert.Equal(0, RepositoryValidator.Run(directory.Path));
    }

    private static int Init(RepositoryDirectory directory) =>
        RepositoryInitializer.Run(directory.Path, new("core", RepositoryBundle.Version));

    internal static void RemoveWorkflowSkills(string root)
    {
        foreach (var skill in WorkflowSkills)
        {
            File.Delete(System.IO.Path.Combine(root, $".github/skills/{skill}/SKILL.md"));
        }
    }

    private sealed class RepositoryDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), $"governance-setup-{Guid.NewGuid():N}");

        public RepositoryDirectory() => Directory.CreateDirectory(Path);

        public void RemoveCustomizationAssets()
        {
            RemoveWorkflowSkills(Path);
            foreach (var target in new[] { ".editorconfig", "style-guide.md" })
            {
                File.Delete(System.IO.Path.Combine(Path, target));
                File.Delete(System.IO.Path.Combine(Path, CustomizationRules.BasePath(target)));
            }
            File.Delete(System.IO.Path.Combine(Path, ".globalconfig"));
            File.Delete(System.IO.Path.Combine(Path, ".github/agents/governance-update-resolver.agent.md"));
        }

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
