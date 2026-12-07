# Mauve.Governance.Testing.XunitV3

Use this adapter to attach Mauve.Governance feature, requirement, and
validation-target metadata to xUnit v3 test methods.

```csharp
using Mauve.Governance.Testing.XunitV3;
using Xunit;

public sealed class CheckoutTests
{
    [Fact]
    [Feature("FEAT-Checkout")]
    [Requirement("FEAT-Checkout-001")]
    public void RejectsExpiredToken() { }
}
```

You can use native `[Trait("Feature", "...")]` and
`[Trait("Requirement", "...")]` attributes instead. The analyzer is a
separate package. Do not combine this adapter with the xUnit v2 adapter in
one test project. For VSTest TRX logging, xUnit v3 requires a VSTest-enabled
runner setup; see the
[test metadata guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/testing-adapters.md).
This adapter targets .NET 10.
