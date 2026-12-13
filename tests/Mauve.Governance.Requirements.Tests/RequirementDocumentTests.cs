using System.Text;
using Mauve.Governance.Requirements;
using Xunit;

namespace Mauve.Governance.Requirements.Tests;

public sealed class RequirementDocumentTests
{
    [Fact]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Reads_sections_requirements_and_original_markdown()
    {
        const string source = "# FEAT-1: Example\r\n## Status\r\n**PLANNED**\r\n" +
            "## Requirements\r\n### FEAT-1-001 - First\r\n**Security:** Safe\r\n" +
            "**Acceptance:** Tested\r\n### FEAT-1-002 Second\r\nBody\r\n" +
            "## Verification\r\nTests\r\n";
        using var stream = Bytes(source);
        var document = RequirementDocument.Parse(stream);

        Assert.Equal("FEAT-1", document.FeatureId);
        Assert.Equal("Example", document.Title);
        Assert.Equal(new[] { "Status", "Requirements", "Verification" }, document.Sections.Select(section => section.Heading));
        Assert.Equal("**PLANNED**\r\n", document.Sections[0].Content);
        Assert.Equal(2, document.Sections[0].Line);
        Assert.Equal(2, document.Requirements.Count);
        Assert.Equal(("FEAT-1-001", "First", 5),
            (document.Requirements[0].Id, document.Requirements[0].Title, document.Requirements[0].Line));
        Assert.Equal("**Security:** Safe\r\n**Acceptance:** Tested\r\n", document.Requirements[0].Content);
        Assert.Equal("**Security:** Safe", Assert.Single(document.Requirements[0].SecurityStatements));
        Assert.Equal("**Acceptance:** Tested", Assert.Single(document.Requirements[0].AcceptanceStatements));
        Assert.Equal(("FEAT-1-002", "Second", "Body\r\n"),
            (document.Requirements[1].Id, document.Requirements[1].Title, document.Requirements[1].Content));
        Assert.Contains("### FEAT-1-001", document.Sections[1].Content, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Reads_evidence_and_multiline_metrics_without_counting_code()
    {
        const string source = """
            # FEAT-1: Example
            ## Requirements
            ### FEAT-1-001 - Sample
            ```
            **Security:** Not evidence
            **Acceptance:** Not evidence
            ```
            **Security:** Safe

            **Acceptance:** Verified
            ## Metrics Impact
            **Instruments:**
            - `requests`
            - `failures`
            ```
            **Tags:** not a declaration
            ```
            **Tags:** route
            """;
        using var stream = Bytes(source);
        var document = RequirementDocument.Parse(stream);
        var requirement = Assert.Single(document.Requirements);
        Assert.Equal("**Security:** Safe", Assert.Single(requirement.SecurityStatements));
        Assert.Equal("**Acceptance:** Verified", Assert.Single(requirement.AcceptanceStatements));
        Assert.Equal(new[] { "Instruments", "Tags" }, document.Metrics.Select(metric => metric.Label));
        Assert.Contains("`requests`", document.Metrics[0].Value, StringComparison.Ordinal);
        Assert.Contains("`failures`", document.Metrics[0].Value, StringComparison.Ordinal);
        Assert.Equal("route", document.Metrics[1].Value);
        Assert.Equal(12, document.Metrics[0].Line);
    }

    [Fact]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Requirement_statements_stop_at_level_one_heading()
    {
        const string source = """
            # FEAT-1: Example
            ## Requirements
            ### FEAT-1-001 - Sample
            #### Detail
            **Security:** In requirement
            **Acceptance:** In requirement
            # Appendix
            **Security:** Outside requirement
            **Acceptance:** Outside requirement
            """;
        using var stream = Bytes(source);
        var requirement = Assert.Single(RequirementDocument.Parse(stream).Requirements);
        Assert.Equal("**Security:** In requirement", Assert.Single(requirement.SecurityStatements));
        Assert.Equal("**Acceptance:** In requirement", Assert.Single(requirement.AcceptanceStatements));
        Assert.DoesNotContain("Appendix", requirement.Content, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Metrics_ignore_html_blocks_without_losing_live_values_or_line_numbers()
    {
        const string source = """
            # FEAT-1: Example
            ## Metrics Impact
            <!--
            **Instruments:** `commented`
            -->
            **Instruments:** `active`
            <!--
            **Tags:** hidden
            -->
            **Privacy:** public
            """;
        using var stream = Bytes(source);
        var metrics = RequirementDocument.Parse(stream).Metrics;
        Assert.Equal(new[] { "Instruments", "Privacy" }, metrics.Select(metric => metric.Label));
        Assert.Equal("`active`", metrics[0].Value);
        Assert.Equal(6, metrics[0].Line);
        Assert.Equal("public", metrics[1].Value);
        Assert.Equal(10, metrics[1].Line);
    }

    [Fact]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Ignores_headings_in_fences_and_html_and_reads_setext_sections()
    {
        const string source = """
            # FEAT-1: Example
            Status
            ------
            **PLANNED**
            ```md
            ## Not a section
            ### FEAT-1-999 - Not a requirement
            ```
            <!--
            ### FEAT-1-998 - Not a requirement
            -->
            ## Requirements
            ###   FEAT-1-001 - Real
            """;
        using var stream = Bytes(source);
        var document = RequirementDocument.Parse(stream);
        Assert.Equal(new[] { "Status", "Requirements" }, document.Sections.Select(section => section.Heading));
        Assert.Equal("FEAT-1-001", Assert.Single(document.Requirements).Id);
        Assert.StartsWith("**PLANNED**", document.Sections[0].Content, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("# FEAT-1", "FEAT-1", "")]
    [InlineData("# FEAT-1 Title", "FEAT-1", "Title")]
    [InlineData("# FEAT-1: A title", "FEAT-1", "A title")]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Feature_title_is_optional(string source, string feature, string title)
    {
        using var stream = Bytes(source);
        var document = RequirementDocument.Parse(stream);
        Assert.Equal(feature, document.FeatureId);
        Assert.Equal(title, document.Title);
        Assert.Empty(document.Requirements);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Text\n# FEAT-1: Title")]
    [InlineData("# FEAT-: Title")]
    [InlineData("# FEAT-!bad: Title")]
    [InlineData("# FEAT-1: Title\n### FEAT-2-001 - Wrong feature")]
    [InlineData("# FEAT-1: Title\n### FEAT-1-! - Invalid")]
    [InlineData("# FEAT-1: Title\n### FEAT-1-001 - One\n### FEAT-1-001 - Two")]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Rejects_invalid_identity_and_requirement_declarations(string source)
    {
        using var stream = Bytes(source);
        Assert.Throws<InvalidDataException>(() => RequirementDocument.Parse(stream));
        Assert.True(stream.CanRead);
    }

    [Theory]
    [InlineData(128, true)]
    [InlineData(129, false)]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Enforces_identifier_component_limits(int length, bool valid)
    {
        var suffix = new string('a', length);
        using var feature = Bytes($"# FEAT-{suffix}: Title");
        using var requirement = Bytes($"# FEAT-1: Title\n### FEAT-1-{suffix} - Title");
        if (valid)
        {
            Assert.Equal($"FEAT-{suffix}", RequirementDocument.Parse(feature).FeatureId);
            Assert.Equal($"FEAT-1-{suffix}", Assert.Single(RequirementDocument.Parse(requirement).Requirements).Id);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => RequirementDocument.Parse(feature));
            Assert.Throws<InvalidDataException>(() => RequirementDocument.Parse(requirement));
        }
    }

    [Fact]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Reads_from_current_position_and_leaves_stream_open()
    {
        using var stream = Bytes("prefix# FEAT-1: Title");
        stream.Position = 6;
        Assert.Equal("Title", RequirementDocument.Parse(stream).Title);
        Assert.True(stream.CanRead);
        Assert.Equal(stream.Length, stream.Position);
    }

    [Fact]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Limit_applies_to_remaining_bytes_not_full_seekable_stream()
    {
        using var stream = Bytes(new string('x', 1024 * 1024) + "# FEAT-1: Title");
        stream.Position = 1024 * 1024;
        Assert.Equal("Title", RequirementDocument.Parse(stream).Title);
    }

    [Fact]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Reads_nonseekable_short_reads_and_split_utf8_bom()
    {
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("# FEAT-1: Café")).ToArray();
        using var stream = new ShortReadStream(bytes);
        Assert.Equal("Café", RequirementDocument.Parse(stream).Title);
        Assert.True(stream.CanRead);
    }

    [Fact]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Rejects_invalid_utf8_and_preserves_stream_ownership()
    {
        using var stream = new ShortReadStream([0xC3, 0x28]);
        Assert.Throws<InvalidDataException>(() => RequirementDocument.Parse(stream));
        Assert.True(stream.CanRead);
    }

    [Theory]
    [InlineData(1048576, true)]
    [InlineData(1048577, false)]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Bounds_nonseekable_input_by_bytes(int length, bool valid)
    {
        var bytes = Encoding.UTF8.GetBytes("# FEAT-1: Test\n".PadRight(length));
        using var stream = new ShortReadStream(bytes, 4096);
        if (valid)
        {
            Assert.Equal("FEAT-1", RequirementDocument.Parse(stream).FeatureId);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => RequirementDocument.Parse(stream));
        }
        Assert.True(stream.CanRead);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Counts_bom_and_multibyte_characters_towards_byte_limit(bool valid)
    {
        var prefix = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("# FEAT-1: Café\n")).ToArray();
        var length = 1024 * 1024 + (valid ? 0 : 1);
        using var stream = new ShortReadStream(prefix.Concat(Enumerable.Repeat((byte)' ', length - prefix.Length)).ToArray(), 4096);
        if (valid)
        {
            Assert.Equal("Café", RequirementDocument.Parse(stream).Title);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => RequirementDocument.Parse(stream));
        }
    }

    [Fact]
    [Trait("Requirement", "FEAT-02/FEAT-02-002")]
    public void Propagates_stream_errors_and_rejects_null()
    {
        using var stream = new ShortReadStream([], fail: true);
        Assert.Throws<IOException>(() => RequirementDocument.Parse(stream));
        Assert.True(stream.CanRead);
        Assert.Throws<ArgumentNullException>(() => RequirementDocument.Parse(null!));
    }

    private static MemoryStream Bytes(string source) => new(Encoding.UTF8.GetBytes(source));

    private sealed class ShortReadStream(byte[] bytes, int maxRead = 1, bool fail = false) : Stream
    {
        private readonly MemoryStream inner = new(bytes);
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) =>
            fail ? throw new IOException("Read failed.") : inner.Read(buffer, offset, Math.Min(count, maxRead));
        public override int Read(Span<byte> buffer) =>
            fail ? throw new IOException("Read failed.") : inner.Read(buffer[..Math.Min(buffer.Length, maxRead)]);
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
