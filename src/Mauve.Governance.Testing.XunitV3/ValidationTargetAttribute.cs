using System;
using Xunit;

namespace Mauve.Governance.Testing.XunitV3;

/// <summary>Restricts a test to an applicable validation target.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ValidationTargetAttribute(string id) : TraitAttribute(Metadata.ValidationTarget, id)
{
}
