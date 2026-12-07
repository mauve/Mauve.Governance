# Mauve.Governance.Testing.MSTest

Use this adapter to give MSTest methods Mauve.Governance feature,
requirement, and validation-target metadata.

```csharp
using Mauve.Governance.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

[TestClass]
public sealed class CheckoutTests
{
    [TestMethod]
    [TestProperty(TestMetadata.Feature, "FEAT-Checkout")]
    [TestProperty(TestMetadata.Requirement, "FEAT-Checkout-001")]
    public void RejectsExpiredToken() { }
}
```

MSTest uses its native `[TestProperty]` attributes. This package does not
provide convenience attributes. Add the separate
`Mauve.Governance.Testing.Analyzers` package if you want compiler diagnostics.
See the [test metadata guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/testing-adapters.md)
for TRX logging and target-specific runs. This adapter targets .NET 10.
