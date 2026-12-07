using System;
using Xunit.Sdk;

namespace Mauve.Governance.Testing.XunitV2;

/// <summary>Restricts a test to an applicable validation target.</summary>
[TraitDiscoverer("Mauve.Governance.Testing.XunitV2.ValidationTargetDiscoverer", "Mauve.Governance.Testing.XunitV2")]
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ValidationTargetAttribute(string id) : Attribute, ITraitAttribute
{
    /// <summary>Gets the validation target identifier.</summary>
    public string Id { get; } = id;
}
