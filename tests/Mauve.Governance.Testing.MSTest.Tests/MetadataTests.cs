using Microsoft.VisualStudio.TestTools.UnitTesting;
using Mauve.Governance.Testing.MSTest;

namespace Mauve.Governance.Testing.MSTest.Tests;

[TestClass]
public sealed class MetadataTests
{
    [TestMethod]
    [TestProperty(Metadata.Feature, "FEAT-Payments")]
    [TestProperty(Metadata.Requirement, "FEAT-Payments-01")]
    [TestProperty(Metadata.Requirement, "FEAT-Payments|FEAT-Payments-04")]
    [TestProperty(Metadata.ValidationTarget, "portable")]
#if GOVERNANCE_TARGET_FIXTURE
    [TestProperty(Metadata.ValidationTarget, "dotnet11")]
#endif
    public void NativeMetadataIsDiscoverable()
    {
        var expectedRuntime = System.Environment.GetEnvironmentVariable("GOVERNANCE_EXPECT_RUNTIME_MAJOR");
        if (expectedRuntime is not null)
        {
            Assert.AreEqual(expectedRuntime, System.Environment.Version.Major.ToString());
        }
        Assert.IsNotNull(typeof(MetadataTests).GetMethod(nameof(NativeMetadataIsDiscoverable)));
    }

    [TestMethod]
    [DataRow(1)]
    [TestProperty(Metadata.Feature, "FEAT-Payments")]
    [TestProperty(Metadata.Requirement, "FEAT-Payments-02")]
    public void ParameterizedMetadataIsDiscoverable(int value) => Assert.AreEqual(1, value);

}
