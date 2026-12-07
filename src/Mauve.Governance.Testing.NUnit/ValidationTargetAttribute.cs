using System;
using NUnit.Framework;

namespace Mauve.Governance.Testing.NUnit;

/// <summary>Restricts a test to an applicable validation target.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ValidationTargetAttribute : PropertyAttribute
{
    /// <summary>Creates a native NUnit validation target property.</summary>
    public ValidationTargetAttribute(string id) : base(Metadata.ValidationTarget, id) { }
}
