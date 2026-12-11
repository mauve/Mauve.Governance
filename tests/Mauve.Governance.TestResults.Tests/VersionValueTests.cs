using Mauve.Governance.Build;

namespace Mauve.Governance.TestResults.Tests;

public sealed class VersionValueTests
{
    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void Parse_preserves_prerelease_and_build_metadata()
    {
        var version = VersionValue.Parse("v1.2.3-rc.1+build.42");

        Assert.Equal(1, version.Major);
        Assert.Equal(2, version.Minor);
        Assert.Equal(3, version.Patch);
        Assert.Equal("rc.1", version.Prerelease);
        Assert.Equal("build.42", version.BuildMetadata);
        Assert.True(version.IsPrerelease);
        Assert.Equal("1.2.3-rc.1+build.42", version.ToString());
        Assert.Equal("1.2.3", VersionValue.Parse("1.2.3").ToString());
        Assert.False(VersionValue.Parse("1.2.3+sha").IsPrerelease);
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void TryParse_rejects_malformed_and_out_of_range_versions()
    {
        string?[] invalid =
        [
            null, "", "1..2.3", "1.2", "1.2.3+", "1.2.3-beta.",
            "1.2.3+sha+other", "1.2.3-rc.01", "01.2.3",
            "1.2.3-rc_bad", "1.2.3+bad metadata", "2147483648.0.0",
        ];

        foreach (var value in invalid)
        {
            Assert.False(VersionValue.TryParse(value, out _), $"Expected invalid version: {value}");
        }

        Assert.Throws<InvalidOperationException>(() => VersionValue.Parse("1.2"));
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-004")]
    public void CompareTo_orders_semantic_versions_and_prerelease_identifiers()
    {
        string[] ascending =
        [
            "1.2.2", "1.2.3-A", "1.2.3-a", "1.2.3-rc",
            "1.2.3-rc.1", "1.2.3-rc.9", "1.2.3-rc.10",
            "1.2.3-rc.99999999999", "1.2.3-rc.100000000000",
            "1.2.3-rc.alpha", "1.2.3", "1.3.0", "2.0.0",
        ];

        for (var index = 1; index < ascending.Length; index++)
        {
            var previous = VersionValue.Parse(ascending[index - 1]);
            var current = VersionValue.Parse(ascending[index]);
            Assert.True(previous.CompareTo(current) < 0, $"{previous} should precede {current}");
            Assert.True(current.CompareTo(previous) > 0, $"{current} should follow {previous}");
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-11")]
    [Trait("Requirement", "FEAT-11-001")]
    public void Equality_and_precedence_ignore_build_metadata_but_preserve_prerelease_case()
    {
        var first = VersionValue.Parse("1.2.3-rc.1+one");
        var second = VersionValue.Parse("1.2.3-rc.1+two");

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Equal(0, first.CompareTo(second));
        Assert.NotEqual(first, VersionValue.Parse("1.2.3-RC.1+one"));
        Assert.NotEqual(first, VersionValue.Parse("1.2.3+one"));
        Assert.Equal(default, VersionValue.Parse("0.0.0"));
    }
}
