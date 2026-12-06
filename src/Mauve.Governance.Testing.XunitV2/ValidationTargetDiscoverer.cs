using System.Collections.Generic;
using System.Linq;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace Mauve.Governance.Testing.XunitV2;

/// <summary>Publishes a validation target trait.</summary>
public sealed class ValidationTargetDiscoverer : ITraitDiscoverer
{
    /// <inheritdoc/>
    public IEnumerable<KeyValuePair<string, string>> GetTraits(IAttributeInfo traitAttribute)
    {
        var values = traitAttribute.GetConstructorArguments();
        yield return new KeyValuePair<string, string>(Metadata.ValidationTarget, values.FirstOrDefault()?.ToString() ?? "");
    }
}
