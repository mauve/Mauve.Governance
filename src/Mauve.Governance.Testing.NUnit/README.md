# Mauve.Governance.Testing.NUnit

Use this adapter to attach Mauve.Governance feature, requirement, and
validation-target metadata to NUnit test methods.

```csharp
using Mauve.Governance.Testing.NUnit;
using NUnit.Framework;

public sealed class CheckoutTests
{
    [Test]
    [Feature("FEAT-Checkout")]
    [Requirement("FEAT-Checkout-001")]
    public void RejectsExpiredToken() { }
}
```

You can use native `[Property("Feature", "...")]` and
`[Property("Requirement", "...")]` attributes instead. The analyzer is a
separate package. See the
[test metadata guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/testing-adapters.md)
for TRX logging and target-specific runs. This adapter targets .NET 10.
