using System;
using Xunit.Sdk;

namespace Mauve.Governance.Testing.XunitV2;

/// <summary>Assigns a requirement of the owning feature to an xUnit v2 test method.</summary>
/// <example><code>
/// [Fact]
/// [Feature("FEAT-Checkout")]
/// [Requirement("FEAT-Checkout", "Checkout-001")]
/// [Requirement("FEAT-Checkout-002")]
/// public void Checkout() { }
/// </code></example>
/// <remarks>Creates a requirement trait.</remarks>
/// <param name="id">A distinct requirement identifier; may be scoped by the overload's feature ID.</param>
[TraitDiscoverer("Mauve.Governance.Testing.XunitV2.RequirementDiscoverer", "Mauve.Governance.Testing.XunitV2")]
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirementAttribute(string id) : Attribute, ITraitAttribute
{
    /// <summary>Assigns a requirement to an explicitly identified feature.</summary>
    /// <param name="featureId">The feature that owns the requirement.</param>
    /// <param name="id">The requirement identifier.</param>
    public RequirementAttribute(string featureId, string id) : this(featureId + "|" + id) { }

    /// <summary>
    /// Gets the requirement identifier.
    /// </summary>
    public string Id { get; } = id;
}
