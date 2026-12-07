using Mauve.Governance.Requirements;
using Xunit;

namespace Mauve.Governance.Requirements.Tests;

public sealed class ValidationTargetsTests
{
    private const string Header = """
        | Target | Description | Prerequisites |
        | --- | --- | --- |
        """;
    private const string Feature = """
        # FEAT-1: Example
        ## Status
        **PARTIAL**
        ## Capability
        Example
        ## Context
        Example
        ## Requirements
        ### FEAT-1-001 - First
        **Security:** Safe
        **Acceptance:** Checked
        ## Metrics Impact
        **Instruments:** none - fixture
        ## Verification
        Test
        ## Diagrams
        None
        """;

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-001")]
    public void Reads_portable_and_consumer_defined_targets()
    {
        using var fixture = new Fixture();
        fixture.Write(Header + "\n| portable | Portable tests | None |\n| dotnet11-aot | AOT tests | SDK |\n");

        var targets = ValidationTargets.Load(fixture.Root);

        Assert.Equal(["portable", "dotnet11-aot"], targets.Select(target => target.Id));
        Assert.Equal("SDK", targets[1].Prerequisites);
    }

    [Theory]
    [InlineData("| azure | Azure tests | Cloud |")]
    [InlineData("| portable | Tests | |\n| portable | Duplicate | |")]
    [InlineData("| portable | Tests | |\n| invalid target | Bad | |")]
    [InlineData("| portable | | |")]
    [InlineData("| portable | Tests | |\n| other | Missing cell |")]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-001")]
    public void Rejects_invalid_catalogs(string rows)
    {
        using var fixture = new Fixture();
        fixture.Write(Header + "\n" + rows + "\n");
        Assert.Throws<InvalidDataException>(() => ValidationTargets.Load(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-001")]
    public void Rejects_fenced_and_linked_catalogs()
    {
        using var fixture = new Fixture();
        fixture.Write("```\n" + Header + "\n| portable | Tests | |\n```\n");
        Assert.Throws<InvalidDataException>(() => ValidationTargets.Load(fixture.Root));
        var target = Path.Combine(fixture.Root, "elsewhere.md");
        File.WriteAllText(target, Header + "\n| portable | Tests | |\n");
        File.Delete(fixture.Path);
        File.CreateSymbolicLink(fixture.Path, target);
        Assert.Throws<InvalidDataException>(() => ValidationTargets.Load(fixture.Root));
    }

    [Theory]
    [InlineData("", "portable,azure")]
    [InlineData("**Validation targets:** `azure`", "azure")]
    [InlineData("```\n**Validation targets:** `unknown`\n```", "portable,azure")]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-001")]
    public void Feature_applicability_defaults_to_all_or_uses_declared_targets(string line, string expected)
    {
        using var fixture = new Fixture();
        fixture.WriteFeature(Feature.Replace("**PARTIAL**", "**PARTIAL**\n\n" + line));
        var result = RequirementDocuments.GetTargetApplicability(fixture.Root, ["portable", "azure"]);
        Assert.Equal(expected.Split(',').Order(), result.Features["FEAT-1"].Order());
        Assert.Equal(expected.Split(',').Order(), result.Requirements["FEAT-1-001"].Order());
    }

    [Theory]
    [InlineData("**Validation targets:** `unknown`")]
    [InlineData("**Validation targets:** `portable`, `portable`")]
    [InlineData("**Validation targets:** portable")]
    [InlineData("**Validation targets:** `portable`\n**Validation targets:** `azure`")]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-001")]
    public void Rejects_invalid_feature_applicability(string line)
    {
        using var fixture = new Fixture();
        fixture.WriteFeature(Feature.Replace("**PARTIAL**", "**PARTIAL**\n\n" + line));
        Assert.Throws<InvalidDataException>(() =>
            RequirementDocuments.GetTargetApplicability(fixture.Root, ["portable", "azure"]));
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-001")]
    public void Requirements_inherit_feature_targets_or_declare_subsets()
    {
        using var fixture = new Fixture();
        var feature = Feature.Replace("**PARTIAL**",
                "**PARTIAL**\n\n**Validation targets:** `portable`, `azure`")
            .Replace("### FEAT-1-001 - First",
                "### FEAT-1-001 - First\n**Validation targets:** `azure`")
            .Replace("## Metrics Impact", """
                ### FEAT-1-002 - Second
                **Security:** Safe
                **Acceptance:** Checked
                ## Metrics Impact
                """);
        fixture.WriteFeature(feature);
        var result = RequirementDocuments.GetTargetApplicability(fixture.Root, ["portable", "azure", "aws"]);
        Assert.Equal(["azure", "portable"], result.Features["FEAT-1"].Order());
        Assert.Equal(["azure"], result.Requirements["FEAT-1-001"]);
        Assert.Equal(["azure", "portable"], result.Requirements["FEAT-1-002"].Order());

        fixture.WriteFeature(feature.Replace("**Validation targets:** `azure`",
            "```\n**Validation targets:** `aws`\n```", StringComparison.Ordinal));
        result = RequirementDocuments.GetTargetApplicability(fixture.Root, ["portable", "azure", "aws"]);
        Assert.Equal(["azure", "portable"], result.Requirements["FEAT-1-001"].Order());
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-001")]
    public void Rejects_invalid_or_misplaced_requirement_targets()
    {
        using var fixture = new Fixture();
        var feature = Feature.Replace("**PARTIAL**", "**PARTIAL**\n\n**Validation targets:** `azure`");
        foreach (var declaration in new[] {
            "**Validation targets:** `portable`",
            "**Validation targets:** `unknown`",
            "**Validation targets:** `azure`, `azure`",
            "**Validation targets:** azure",
            "**Validation targets:** `azure`\n**Validation targets:** `azure`"
        })
        {
            fixture.WriteFeature(feature.Replace("### FEAT-1-001 - First",
                "### FEAT-1-001 - First\n" + declaration));
            Assert.Throws<InvalidDataException>(() =>
                RequirementDocuments.GetTargetApplicability(fixture.Root, ["portable", "azure"]));
        }
        fixture.WriteFeature(feature.Replace("## Context", "## Context\n**Validation targets:** `azure`"));
        Assert.Throws<InvalidDataException>(() =>
            RequirementDocuments.GetTargetApplicability(fixture.Root, ["portable", "azure"]));
    }

    private sealed class Fixture : IDisposable
    {
        public string Root { get; } = System.IO.Path.Combine(System.IO.Path.GetFullPath("."),
            "targets-test-" + Guid.NewGuid().ToString("N"));
        public string Path => System.IO.Path.Combine(Root, "docs", "validation-targets.md");

        public Fixture() => Directory.CreateDirectory(System.IO.Path.Combine(Root, "docs"));
        public void Write(string content) => File.WriteAllText(Path, content);
        public void WriteFeature(string content)
        {
            var directory = System.IO.Path.Combine(Root, "docs", "Requirements");
            Directory.CreateDirectory(System.IO.Path.Combine(directory, "Planned"));
            File.WriteAllText(System.IO.Path.Combine(directory, "README.md"), "Active");
            File.WriteAllText(System.IO.Path.Combine(directory, "Planned", "README.md"), "Planned");
            File.WriteAllText(System.IO.Path.Combine(directory, "FEAT-1-Example.md"), content);
        }
        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
