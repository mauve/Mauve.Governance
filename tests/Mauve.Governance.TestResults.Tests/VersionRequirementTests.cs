using Mauve.Governance.Tool;

namespace Mauve.Governance.TestResults.Tests;

public sealed class VersionRequirementTests
{
    [Theory]
    [InlineData("1.2.3", true)]
    [InlineData("=1.2.3", true)]
    [InlineData("1.2.4", false)]
    [InlineData(">=1.2.3", true)]
    [InlineData(">=1.2.4", false)]
    [InlineData(">1.2.2", true)]
    [InlineData(">1.2.3", false)]
    [InlineData("<=1.2.3", true)]
    [InlineData("<=1.2.2", false)]
    [InlineData("<1.2.4", true)]
    [InlineData("<1.2.3", false)]
    [InlineData("!1.2.4", true)]
    [InlineData("!1.2.3", false)]
    [InlineData("!=1.2.4", true)]
    [InlineData("!=1.2.3", false)]
    [InlineData(" >=1.0.0, !1.2.4, <1.10.0 ", true)]
    [InlineData(">=1.0.0,!1.2.3,<2.0.0", false)]
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Compares_all_release_version_constraints(string requirement, bool expected)
    {
        Assert.True(VersionRequirement.TryParse(requirement, out var parsed));
        Assert.NotNull(parsed);
        Assert.Equal(expected, parsed.IsSatisfiedBy(new Version(1, 2, 3)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("01.2.3")]
    [InlineData("1.2.3-preview")]
    [InlineData(">=1.2.3,")]
    [InlineData(">2.0.0,invalid")]
    [InlineData("==1.2.3")]
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Rejects_invalid_constraints_even_after_a_nonmatching_constraint(string requirement)
    {
        Assert.False(VersionRequirement.TryParse(requirement, out var parsed));
        Assert.Null(parsed);
    }

    [Fact]
    [Trait("Feature", "FEAT-07")]
    [Trait("Requirement", "FEAT-07-001")]
    public void Parsed_requirement_can_be_reused_for_multiple_versions()
    {
        Assert.True(VersionRequirement.TryParse(">=1.2.0,!1.2.3,<2.0.0", out var requirement));
        Assert.NotNull(requirement);
        Assert.True(requirement.IsSatisfiedBy(new Version(1, 2, 0)));
        Assert.False(requirement.IsSatisfiedBy(new Version(1, 2, 3)));
        Assert.False(requirement.IsSatisfiedBy(new Version(2, 0, 0)));
    }
}
