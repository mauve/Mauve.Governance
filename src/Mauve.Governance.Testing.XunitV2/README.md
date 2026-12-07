# Mauve.Governance.Testing.XunitV2

Use this adapter to attach Mauve.Governance feature, requirement, and
validation-target metadata to xUnit v2 test methods.

```csharp
using Mauve.Governance.Testing.XunitV2;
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
separate package. Do not combine this adapter with the xUnit v3 adapter in
one test project. See the
[test metadata guide](https://github.com/mauve/Mauve.Governance/blob/main/docs/testing-adapters.md).
This adapter targets `netstandard2.0`.
