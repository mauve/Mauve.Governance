using Mauve.Governance.Tool;

namespace Mauve.Governance.TestResults.Tests;

public sealed class ValidationMatrixStatusSummaryTests
{
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    [Fact]
    public void SummarizeStatusCounts_IncludesEachStatusSeparatelyInStableOrder()
    {
        MatrixCell[] cells =
        [
            Cell("Failed"),
            Cell("Incomplete"),
            Cell("Missing"),
            Cell("ManualPending"),
            Cell("Mixed"),
            Cell("Waived"),
            Cell("Passed"),
            Cell("Missing"),
            Cell("NotObserved")
        ];

        Assert.Equal("Failed=1, Incomplete=1, ManualPending=1, Missing=2, Mixed=1, " +
            "NotObserved=1, Passed=1, Waived=1",
            ValidationMatrix.SummarizeStatusCounts(cells));
    }

    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    [Fact]
    public void SummarizeStatusCounts_ReportsWhenThereAreNoCells()
    {
        Assert.Equal("none", ValidationMatrix.SummarizeStatusCounts([]));
    }

    private static MatrixCell Cell(string status) =>
        new("", "", "", status, "", [], []);
}
