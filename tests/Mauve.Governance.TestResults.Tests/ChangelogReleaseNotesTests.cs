using Mauve.Governance.Build;

namespace Mauve.Governance.TestResults.Tests;

public sealed class ChangelogReleaseNotesTests
{
    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-001")]
    public void ExtractReleaseNotes_uses_same_minor_window_by_default()
    {
        var path = WriteChangelog(
            "## [0.19.1] - 2026-12-12\n\n### Fixed\n\n- Fix point release regression.\n\n## [0.19.0] - 2026-12-11\n\n### Added\n\n- Add the version-aware release note task.\n\n## [0.18.0] - 2026-12-07\n\n### Changed\n\n- Older release content should be excluded.\n");

        var notes = ChangelogReleaseNotes.ExtractReleaseNotes(path, "0.19.1");

        Assert.Contains("Fix point release regression", notes);
        Assert.Contains("Add the version-aware release note task", notes);
        Assert.DoesNotContain("Older release content should be excluded", notes);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-003")]
    public void ExtractReleaseNotes_respects_configured_release_count()
    {
        var path = WriteChangelog(
            "## [2.3.3] - 2026-12-12\n\n### Fixed\n\n- Fix 2.3.3.\n\n## [2.3.2] - 2026-12-11\n\n### Changed\n\n- Update 2.3.2.\n\n## [2.3.1] - 2026-12-10\n\n### Added\n\n- Add 2.3.1.\n\n## [2.2.0] - 2026-12-05\n\n### Added\n\n- Older minor release.\n");

        var notes = ChangelogReleaseNotes.ExtractReleaseNotes(path, "2.3.3", 1);

        Assert.Contains("Fix 2.3.3", notes);
        Assert.DoesNotContain("Update 2.3.2", notes);
        Assert.DoesNotContain("Older minor release", notes);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void ExtractReleaseNotes_rejects_zero_window_size()
    {
        var path = WriteChangelog("## [9.9.9] - 2026-12-12\n\n### Fixed\n\n- Fix zero window.\n");

        var error = Assert.Throws<InvalidOperationException>(() =>
            ChangelogReleaseNotes.ExtractReleaseNotes(path, "9.9.9", 0));

        Assert.Contains("ReleaseCount", error.Message);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void ExtractReleaseNotes_rejects_missing_version_entry()
    {
        var path = WriteChangelog("## [1.4.0] - 2026-12-12\n\n### Added\n\n- Keep this for a different version.\n");

        var error = Assert.Throws<InvalidOperationException>(() =>
            ChangelogReleaseNotes.ExtractReleaseNotes(path, "1.5.0"));

        Assert.Contains("does not match a changelog heading", error.Message);
    }

    private static string WriteChangelog(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.md");
        File.WriteAllText(path, content);
        return path;
    }
}
