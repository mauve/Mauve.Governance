using Mauve.Governance.Build;

namespace Mauve.Governance.TestResults.Tests;

public sealed class ChangelogReleaseNotesTests
{
    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-001")]
    public void ExtractReleaseNotes_uses_same_minor_window_by_default()
    {
        using var stream = CreateChangelogStream(
            "## [0.19.1] - 2026-12-12\n\n### Fixed\n\n- Fix point release regression.\n\n## [0.19.0] - 2026-12-11\n\n### Added\n\n- Add the version-aware release note task.\n\n## [0.18.0] - 2026-12-07\n\n### Changed\n\n- Older release content should be excluded.\n");

        var notes = ChangelogReleaseNotes.ExtractReleaseNotes(stream, "0.19.1");

        Assert.Contains("Fix point release regression", notes);
        Assert.Contains("Add the version-aware release note task", notes);
        Assert.DoesNotContain("Older release content should be excluded", notes);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-003")]
    public void ExtractReleaseNotes_respects_configured_release_count()
    {
        using var stream = CreateChangelogStream(
            "## [2.3.3] - 2026-12-12\n\n### Fixed\n\n- Fix 2.3.3.\n\n## [2.3.2] - 2026-12-11\n\n### Changed\n\n- Update 2.3.2.\n\n## [2.3.1] - 2026-12-10\n\n### Added\n\n- Add 2.3.1.\n\n## [2.2.0] - 2026-12-05\n\n### Added\n\n- Older minor release.\n");

        var notes = ChangelogReleaseNotes.ExtractReleaseNotes(stream, "2.3.3", 1);

        Assert.Contains("Fix 2.3.3", notes);
        Assert.DoesNotContain("Update 2.3.2", notes);
        Assert.DoesNotContain("Older minor release", notes);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void ExtractReleaseNotes_rejects_zero_window_size()
    {
        using var stream = CreateChangelogStream("## [9.9.9] - 2026-12-12\n\n### Fixed\n\n- Fix zero window.\n");

        var error = Assert.Throws<InvalidOperationException>(() =>
            ChangelogReleaseNotes.ExtractReleaseNotes(stream, "9.9.9", 0));

        Assert.Contains("ReleaseCount", error.Message);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void ExtractReleaseNotes_rejects_invalid_negative_window_size()
    {
        using var stream = CreateChangelogStream("## [9.9.9] - 2026-12-12\n\n### Fixed\n\n- Fix negative window.\n");

        var error = Assert.Throws<InvalidOperationException>(() =>
            ChangelogReleaseNotes.ExtractReleaseNotes(stream, "9.9.9", -2));

        Assert.Contains("ReleaseCount", error.Message);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void VersionValue_orders_prerelease_identifiers_semver()
    {
        var earlier = VersionValue.Parse("1.2.3-rc.9");
        var later = VersionValue.Parse("1.2.3-rc.10");
        var stable = VersionValue.Parse("1.2.3");

        Assert.True(earlier.CompareTo(later) < 0);
        Assert.True(stable.CompareTo(earlier) > 0);
        Assert.True(VersionValue.Parse("1.2.3-rc").CompareTo(earlier) < 0);
        Assert.True(VersionValue.Parse("1.2.3-rc.99999999999").CompareTo(VersionValue.Parse("1.2.3-rc.100000000000")) < 0);
        Assert.True(VersionValue.Parse("1.2.3-A").CompareTo(VersionValue.Parse("1.2.3-a")) < 0);
        Assert.True(VersionValue.Parse("1.2.3-rc.1").CompareTo(VersionValue.Parse("1.2.3-rc.alpha")) < 0);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void ExtractReleaseNotes_rejects_missing_version_entry()
    {
        using var stream = CreateChangelogStream("## [1.4.0] - 2026-12-12\n\n### Added\n\n- Keep this for a different version.\n");

        var error = Assert.Throws<InvalidOperationException>(() =>
            ChangelogReleaseNotes.ExtractReleaseNotes(stream, "1.5.0"));

        Assert.Contains("does not match a changelog heading", error.Message);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void VersionValue_throws_for_invalid_semver_shapes()
    {
        Assert.False(VersionValue.TryParse("1..2.3", out _));
        Assert.False(VersionValue.TryParse("1.2", out _));
        Assert.False(VersionValue.TryParse("1.2.3+", out _));
        Assert.False(VersionValue.TryParse("1.2.3-beta.", out _));
        Assert.False(VersionValue.TryParse("1.2.3+sha+other", out _));
        Assert.False(VersionValue.TryParse("1.2.3-rc.01", out _));
        Assert.False(VersionValue.TryParse("01.2.3", out _));
        Assert.False(VersionValue.TryParse("1.2.3-rc_bad", out _));
        Assert.Equal("1.2.3", VersionValue.Parse("1.2.3").ToString());
        Assert.Equal("1.2.3-beta.1", VersionValue.Parse("1.2.3-beta.1").ToString());
        Assert.Equal("1.2.3+sha", VersionValue.Parse("1.2.3+sha").ToString());
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-001")]
    public void ExtractReleaseNotes_matches_versions_ignoring_build_metadata()
    {
        using var stream = CreateChangelogStream("## [1.2.3+original] - 2026-12-12\n\n- Notes.\n");

        Assert.Contains("Notes.", ChangelogReleaseNotes.ExtractReleaseNotes(stream, "1.2.3+other"));
        Assert.Equal(VersionValue.Parse("1.2.3+original"), VersionValue.Parse("1.2.3+other"));
        Assert.Equal(VersionValue.Parse("1.2.3+original").GetHashCode(), VersionValue.Parse("1.2.3+other").GetHashCode());
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void ExtractReleaseNotes_rejects_duplicate_versions_with_different_metadata()
    {
        using var stream = CreateChangelogStream(
            "## [1.2.3+one] - 2026-12-12\n\n- One.\n\n## [1.2.3+two] - 2026-12-13\n\n- Two.\n");

        Assert.Throws<InvalidOperationException>(() => ChangelogReleaseNotes.ExtractReleaseNotes(stream, "1.2.3"));
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-001")]
    public void ExtractReleaseNotes_excludes_newer_prerelease_versions()
    {
        using var stream = CreateChangelogStream(
            "## [1.2.3-rc.10] - 2026-12-13\n\n- Later.\n\n## [1.2.3-rc.9] - 2026-12-12\n\n- Current.\n");

        var notes = ChangelogReleaseNotes.ExtractReleaseNotes(stream, "1.2.3-rc.9");

        Assert.Contains("Current.", notes);
        Assert.DoesNotContain("Later.", notes);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void ExtractReleaseNotes_rejects_missing_changelog_file()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.md");
        Assert.Throws<FileNotFoundException>(() =>
            ChangelogReleaseNotes.ExtractReleaseNotes(missingPath, "1.2.3"));
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void ExtractReleaseNotes_rejects_empty_version_section()
    {
        using var stream = CreateChangelogStream("## [1.2.3] - 2026-12-12\n");

        var error = Assert.Throws<InvalidOperationException>(() =>
            ChangelogReleaseNotes.ExtractReleaseNotes(stream, "1.2.3"));

        Assert.Contains("empty", error.Message);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void ExtractReleaseNotes_rejects_duplicate_heading_matches()
    {
        using var stream = CreateChangelogStream(
            "## [1.2.3] - 2026-12-12\n\n### Fixed\n\n- One.\n\n## [1.2.3] - 2026-12-13\n\n### Fixed\n\n- Two.\n");

        var error = Assert.Throws<InvalidOperationException>(() =>
            ChangelogReleaseNotes.ExtractReleaseNotes(stream, "1.2.3"));

        Assert.Contains("Multiple changelog headings", error.Message);
    }

    private static MemoryStream CreateChangelogStream(string content)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(content);
        return new MemoryStream(bytes);
    }
}
