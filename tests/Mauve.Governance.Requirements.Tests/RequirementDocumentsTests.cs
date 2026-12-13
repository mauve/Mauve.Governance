using Mauve.Governance.Requirements;
using System.Text;
using Xunit;

namespace Mauve.Governance.Requirements.Tests;

public sealed class RequirementDocumentsTests
{
    private const string Active = """
        # FEAT-1: Capability
        ## Status
        **PARTIAL**
        ## Capability
        Example
        ## Context
        Example
        ## Requirements
        ### FEAT-1-001 - Condition
        **Security:** Safe
        **Acceptance:** Verified
        ## Metrics Impact
        **Instruments:** none - fixture
        ## Verification
        Tests
        ## Diagrams
        None
        """;

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Absent_lifecycle_is_optional()
    {
        using var fixture = new FeatureDirectory();
        RequirementDocuments.Validate(fixture.Root);
        var features = RequirementDocuments.SummarizeFeatures(fixture.Root);
        Assert.Empty(features.Active);
        Assert.Empty(features.Planned);
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Valid_active_and_planned_requirements()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active);
        fixture.WritePlanned("# FEAT-1: Future\n## Status\n**PLANNED**\n### FEAT-1-002 - Later\n");
        RequirementDocuments.Validate(fixture.Root);
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Titles_use_validated_headings_and_prefer_active_feature_titles()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active.Replace("## Capability", """
            ```
            ### FEAT-1-999 - Not a heading
            ```
            ## Capability
            """, StringComparison.Ordinal).Replace("### FEAT-1-001", "###   FEAT-1-001", StringComparison.Ordinal));
        fixture.WritePlanned("# FEAT-1: Future\n## Status\n**PLANNED**\n###  FEAT-1-002 - Later\n");
        var titles = RequirementDocuments.GetTitles(fixture.Root);
        Assert.Equal("Capability", titles.Features["FEAT-1"]);
        Assert.Equal("Condition", titles.Requirements["FEAT-1-001"]);
        Assert.Equal("Later", titles.Requirements["FEAT-1-002"]);
        Assert.False(titles.Requirements.ContainsKey("FEAT-1-999"));
        RequirementDocuments.Validate(fixture.Root);
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Conflicting_feature_titles_are_unavailable_without_invalidating_documents()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active);
        File.WriteAllText(Path.Combine(fixture.Requirements, "FEAT-1-Other.md"),
            Active.Replace("# FEAT-1: Capability", "# FEAT-1: Other", StringComparison.Ordinal)
                .Replace("FEAT-1-001", "FEAT-1-003", StringComparison.Ordinal));
        fixture.WritePlanned("# FEAT-1: Future\n## Status\n**PLANNED**\n### FEAT-1-002 - Later\n");
        RequirementDocuments.Validate(fixture.Root);
        var titles = RequirementDocuments.GetTitles(fixture.Root);
        Assert.True(titles.Features.ContainsKey("FEAT-1"));
        Assert.Null(titles.Features["FEAT-1"]);
        Assert.Equal("Condition", titles.Requirements["FEAT-1-003"]);
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Fenced_headings_do_not_define_sections_or_requirements()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active.Replace("## Capability", """
            ~~~markdown
            ## Fake
            ### FEAT-1-999 - Fake
            ~~~
            ## Capability
            """, StringComparison.Ordinal));
        RequirementDocuments.Validate(fixture.Root);
        fixture.WriteActive(Active.Replace("## Capability", "~~~\n## Capability\n~~~", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Fenced_evidence_and_planned_markers_do_not_count()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active.Replace("**Security:** Safe", "```\n**Security:** Safe\n```", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        fixture.WriteActive(Active);
        fixture.WritePlanned("# FEAT-1: Future\n## Status\n```\n**PLANNED**\n```\n### FEAT-1-002 - Later\n");
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Setext_section_is_structural_and_order_is_enforced()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active.Replace("## Capability\nExample", "\nCapability\n----------\nExample", StringComparison.Ordinal));
        RequirementDocuments.Validate(fixture.Root);
        fixture.WriteActive(Active.Replace("## Capability\nExample", "\nUnknown\n-------\nExample", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Duplicate_ids_across_lifecycle_fail()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active);
        fixture.WritePlanned("# FEAT-1: Future\n## Status\n**PLANNED**\n### FEAT-1-001 - Duplicate\n");
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Rejects_oversized_and_linked_documents()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(new string('x', 1024 * 1024 + 1));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        fixture.WriteActive(Active);
        var linked = Path.Combine(fixture.Requirements, "FEAT-1-Linked.md");
        File.CreateSymbolicLink(linked, Path.Combine(fixture.Requirements, "FEAT-1-Valid.md"));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Rejects_oversized_multibyte_utf8_content()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active + new string('é', 600_000));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Read_rejects_stream_that_grows_beyond_reported_length()
    {
        using var stream = new UnderreportedLengthStream(new byte[1024 * 1024 + 1]);
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.ReadBounded(stream));
        Assert.Equal(1024 * 1024 + 1, stream.Position);
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Utf8_bom_is_accepted_and_invalid_utf8_is_rejected()
    {
        using var fixture = new FeatureDirectory();
        File.WriteAllText(Path.Combine(fixture.Requirements, "FEAT-1-Valid.md"), Active,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        RequirementDocuments.Validate(fixture.Root);
        File.WriteAllBytes(Path.Combine(fixture.Requirements, "FEAT-1-Valid.md"), [0xC3, 0x28]);
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Rejects_missing_or_linked_lifecycle_readme()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active);
        var readme = Path.Combine(fixture.Requirements, "README.md");
        File.Delete(readme);
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        File.CreateSymbolicLink(readme, Path.Combine(fixture.Requirements, "Planned", "README.md"));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Theory]
    [InlineData("### FEAT-2-001 - Wrong feature")]
    [InlineData("### FEAT-1-! - Invalid suffix")]
    [InlineData("### FEAT-1-001 - Duplicate\n### FEAT-1-001 - Duplicate")]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Rejects_cross_feature_malformed_and_duplicate_ids(string replacement)
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active.Replace("### FEAT-1-001 - Condition", replacement, StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Extension_sections_are_allowed_only_between_requirements_and_metrics()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active.Replace("## Metrics Impact", "## Design\nD\n## Implementation Plan\nP\n## Metrics Impact", StringComparison.Ordinal));
        RequirementDocuments.Validate(fixture.Root);
        fixture.WriteActive(Active.Replace("## Metrics Impact", "## Implementation Plan\nP\n## Design\nD\n## Metrics Impact", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        fixture.WriteActive(Active.Replace("## Diagrams\nNone", "## Diagrams\nNone\n## Design\nD", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Strict_planned_mode_applies_structural_checks_and_counts_planned_work()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active);
        fixture.WritePlanned("# FEAT-1: Future\n## Status\n**PLANNED**\n### FEAT-1-002 - Later\n");
        RequirementDocuments.Validate(fixture.Root);
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root, strictPlanned: true));
        Assert.Equal(new RequirementSummary(1, 1, 1, 1), RequirementDocuments.Summarize(fixture.Root));
        var features = RequirementDocuments.SummarizeFeatures(fixture.Root);
        Assert.Collection(features.Active,
            feature => Assert.Equal(new FeatureRequirementSummary("FEAT-1", 1), feature));
        Assert.Collection(features.Planned,
            feature => Assert.Equal(new FeatureRequirementSummary("FEAT-1", 1), feature));
        fixture.WritePlanned(Active.Replace("**PARTIAL**", "**PLANNED**", StringComparison.Ordinal)
            .Replace("FEAT-1-001", "FEAT-1-002", StringComparison.Ordinal));
        RequirementDocuments.Validate(fixture.Root, strictPlanned: true);
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Metrics_impact_must_declare_instruments_with_labels_or_a_reason()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active.Replace("**Instruments:** none - fixture", "Prose only", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        fixture.WriteActive(Active.Replace("**Instruments:** none - fixture", "**Instruments:** none", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        fixture.WriteActive(Active.Replace("**Instruments:** none - fixture", "**Instruments:** `mb.jobs`", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        fixture.WriteActive(Active.Replace("**Instruments:** none - fixture", """
            ```
            **Instruments:** `example.instrument`
            ```
            """, StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        fixture.WriteActive(Active.Replace("**Instruments:** none - fixture", """
            <!--
            **Instruments:** none - commented out
            -->
            """, StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        fixture.WriteActive(Active.Replace("**Instruments:** none - fixture",
            "**Instruments:** `mb.jobs`\n**Emission points:** a\n**Tags:** b\n**Privacy:** c\n**Dashboards:** d\n**Tests:** e",
            StringComparison.Ordinal));
        RequirementDocuments.Validate(fixture.Root);
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Diagnostic_codes_and_instruments_must_be_unique_across_documents()
    {
        using var fixture = new FeatureDirectory();
        fixture.WriteActive(Active.Replace("## Diagrams", "**Diagnostics:** `MB-X-0001`, `MB-X-0002`\n## Diagrams", StringComparison.Ordinal));
        RequirementDocuments.Validate(fixture.Root);
        fixture.WritePlanned("# FEAT-1: Future\n## Status\n**PLANNED**\n**Diagnostics:** `MB-X-0002`\n### FEAT-1-002 - Later\n");
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        fixture.WritePlanned("# FEAT-1: Future\n## Status\n**PLANNED**\n**Diagnostics:** MB-X-0003\n### FEAT-1-002 - Later\n");
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        fixture.WritePlanned("# FEAT-1: Future\n## Status\n**PLANNED**\n## Metrics Impact\n**Instruments:** `a`, `a`\n### FEAT-1-002 - Later\n");
        Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
    }

    [Fact]
    [Trait("Feature", "FEAT-02")]
    [Trait("Requirement", "FEAT-02-002")]
    public void Metrics_instrument_lists_ignore_nested_tags_and_report_duplicate_locations()
    {
        using var fixture = new FeatureDirectory();
        fixture.WritePlanned("""
            # FEAT-1: Future
            ## Status
            **PLANNED**
            ## Metrics Impact
            **Instruments:**
            - `feature.one`
              - tag: `kind`
            """);
        File.WriteAllText(Path.Combine(fixture.Requirements, "Planned", "FEAT-2-Future.md"), """
            # FEAT-2: Future
            ## Status
            **PLANNED**
            ## Metrics Impact
              ```markdown
              **Instruments:** `feature.one`
              ```
            **Instruments:**
            - `feature.two`
                `feature.three`
              - tag: `kind`
            """);
        RequirementDocuments.Validate(fixture.Root);

        File.WriteAllText(Path.Combine(fixture.Requirements, "Planned", "FEAT-2-Future.md"), """
            # FEAT-2: Future
            ## Status
            **PLANNED**
            ## Metrics Impact
            **Instruments:**
              - `feature.two`,
                `feature.one`
              - tag: `kind`
            """);
        var exception = Assert.Throws<InvalidDataException>(() => RequirementDocuments.Validate(fixture.Root));
        Assert.Contains("Duplicate instrument declaration 'feature.one'", exception.Message);
        Assert.Contains("FEAT-1-Future.md:", exception.Message);
        Assert.Contains("FEAT-2-Future.md:", exception.Message);
    }

    private sealed class FeatureDirectory : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetFullPath("."), "requirements-test-" + Guid.NewGuid().ToString("N"));
        public string Requirements => Path.Combine(Root, "docs", "Requirements");

        public FeatureDirectory()
        {
            Directory.CreateDirectory(Path.Combine(Requirements, "Planned"));
            File.WriteAllText(Path.Combine(Requirements, "README.md"), "Active");
            File.WriteAllText(Path.Combine(Requirements, "Planned", "README.md"), "Planned");
        }

        public void WriteActive(string text) =>
            File.WriteAllText(Path.Combine(Requirements, "FEAT-1-Valid.md"), text);

        public void WritePlanned(string text) =>
            File.WriteAllText(Path.Combine(Requirements, "Planned", "FEAT-1-Future.md"), text);

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }

    private sealed class UnderreportedLengthStream(byte[] content) : MemoryStream(content)
    {
        public override long Length => 0;
    }
}
