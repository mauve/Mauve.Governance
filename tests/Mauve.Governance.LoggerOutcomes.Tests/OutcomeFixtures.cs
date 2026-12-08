#if GOVERNANCE_OUTCOME_FIXTURE || GOVERNANCE_CLEANUP_FIXTURE
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Mauve.Governance.LoggerOutcomes.Tests;

[TestClass]
public sealed class OutcomeFixtures
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    [TestProperty("Feature", "FEAT-03")]
    [TestProperty("Requirement", "FEAT-03-003")]
    public void Parameterized_pass_and_fail(bool shouldFail)
    {
        Assert.IsFalse(shouldFail, "Intentional failure to verify observed TRX outcomes.");
    }
    [TestMethod]
    [Ignore]
    [TestProperty("Feature", "FEAT-03")]
    [TestProperty("Requirement", "FEAT-03-003")]
    public void Explicitly_skipped()
    {
        Assert.Fail("An ignored test must not execute.");
    }

#if GOVERNANCE_CLEANUP_FIXTURE
    [AssemblyCleanup]
    public static void Assembly_cleanup_fails() =>
        throw new System.InvalidOperationException("Intentional assembly cleanup failure fixture.");
#endif
}
#endif
