using System.Linq;
using Microsoft.CodeAnalysis;

namespace Mauve.Governance.Testing.Analyzers;

internal static class MetadataAttributes
{
    internal static bool TryMetadata(AttributeData attribute, out string key, out string value)
    {
        key = "";
        value = "";
        var type = attribute.AttributeClass;
        if (type != null && IsGovernanceWrapper(type, out key) &&
            attribute.ConstructorArguments.Length is 1 or 2 &&
            attribute.ConstructorArguments.All(argument => argument.Kind == TypedConstantKind.Primitive))
        {
            value = attribute.ConstructorArguments.Length == 2 && key == "Requirement"
                ? (attribute.ConstructorArguments[0].Value as string ?? "") + "|" +
                  (attribute.ConstructorArguments[1].Value as string ?? "")
                : attribute.ConstructorArguments[0].Value as string ?? "";
            return true;
        }

        if (!Derives(type, "Microsoft.VisualStudio.TestTools.UnitTesting.TestPropertyAttribute") &&
            !Derives(type, "Xunit.TraitAttribute") &&
            !Derives(type, "NUnit.Framework.PropertyAttribute"))
        {
            return false;
        }

        if (attribute.ConstructorArguments.Length >= 2 &&
            attribute.ConstructorArguments[0].Kind == TypedConstantKind.Primitive &&
            attribute.ConstructorArguments[1].Kind == TypedConstantKind.Primitive &&
            attribute.ConstructorArguments[0].Value is string name)
        {
            key = name;
            value = attribute.ConstructorArguments[1].Value as string ?? "";
            return true;
        }

        return false;
    }

    internal static bool IsGovernanceWrapper(INamedTypeSymbol type, out string key)
    {
        var name = type.ToDisplayString();
        foreach (var framework in new[] { "XunitV2", "XunitV3", "NUnit" })
        {
            var prefix = "Mauve.Governance.Testing." + framework + ".";
            if (name == prefix + "FeatureAttribute")
            {
                key = "Feature";
                return true;
            }
            if (name == prefix + "RequirementAttribute")
            {
                key = "Requirement";
                return true;
            }
            if (name == prefix + "ValidationTargetAttribute")
            {
                key = "ValidationTarget";
                return true;
            }
        }

        key = "";
        return false;
    }

    internal static bool Derives(INamedTypeSymbol? type, string fullName)
    {
        for (; type != null; type = type.BaseType)
        {
            if (type.ToDisplayString() == fullName)
            {
                return true;
            }
        }

        return false;
    }
}
