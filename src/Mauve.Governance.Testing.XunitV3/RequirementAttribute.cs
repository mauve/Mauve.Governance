using System;
using Xunit;

namespace Mauve.Governance.Testing.XunitV3;

/// <summary>Assigns a requirement of the owning feature to an xUnit v3 test method.</summary>
/// <example><code>
/// [Fact]
/// [Feature("FEAT-Checkout")]
/// [Requirement("FEAT-Checkout", "Checkout-001")]
/// [Requirement("FEAT-Checkout-002")]
/// public void Checkout() { }
/// </code></example>
/// <remarks>Creates a requirement trait.</remarks>
/// <param name="id">A distinct requirement identifier; may be scoped by the overload's feature ID.</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirementAttribute(string id) : TraitAttribute(Metadata.Requirement, id)
{
    /// <summary>Assigns a requirement to an explicitly identified feature.</summary>
    /// <param name="featureId">The feature that owns the requirement.</param>
    /// <param name="id">The requirement identifier.</param>
    public RequirementAttribute(string featureId, string id) :
        this(featureId + "|" + id) { }
}
