using Mauve.Governance.Testing.XunitV3;
using Xunit;

namespace Mauve.Governance.Testing.XunitV3.Tests;

public sealed class MetadataTests
{
    [Fact]
    [Trait(Metadata.Requirement, "FEAT-Payments/FEAT-Payments-01 Native metadata")]
    [Trait(Metadata.ValidationTarget, "portable")]
#if GOVERNANCE_TARGET_FIXTURE
    [Trait(Metadata.ValidationTarget, "dotnet11")]
#endif
    public void NativeMetadataIsDiscoverable() => Assert.True(true);

    [Theory]
    [InlineData(1)]
    [Trait(Metadata.Feature, "FEAT-Payments")]
    [Trait(Metadata.Requirement, "FEAT-Payments-02")]
    public void ParameterizedMetadataIsDiscoverable(int value) => Assert.Equal(1, value);

    [Fact]
    [Requirement("FEAT-Payments", "FEAT-Payments-03 Convenience metadata")]
    [Requirement("FEAT-Payments", "FEAT-Payments-04")]
    [ValidationTarget("portable")]
#if GOVERNANCE_TARGET_FIXTURE
    [ValidationTarget("dotnet11")]
#endif
    public void ConvenienceMetadataIsDiscoverable() => Assert.True(true);
}
