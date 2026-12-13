using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Mauve.Governance.Metadata;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Mauve.Governance.Testing.Analyzers;

[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class TestMetadataAnalyzer : DiagnosticAnalyzer
{
    public const string MissingFeatureId = "MGTEST001";
    public const string InvalidFeatureId = "MGTEST002";
    public const string InvalidRequirementId = "MGTEST003";
    public const string ConflictingMetadataId = "MGTEST004";
    public const string InvalidValidationTargetId = "MGTEST005";
    public const string PreferCombinedMetadataId = "MGTEST006";
    public const string UnknownRequirementId = "MGTEST007";
    public const string InvalidRequirementInventoryId = "MGTEST008";

    private static readonly DiagnosticDescriptor MissingFeature = Rule(
        MissingFeatureId, "Missing feature", "Test '{0}' must declare an owning feature");
    private static readonly DiagnosticDescriptor InvalidFeature = Rule(
        InvalidFeatureId, "Invalid feature", "Feature '{0}' must be a valid FEAT- identifier");
    private static readonly DiagnosticDescriptor InvalidRequirement = Rule(
        InvalidRequirementId, "Invalid requirement", "Requirement '{0}' must belong to the test's feature");
    private static readonly DiagnosticDescriptor ConflictingMetadata = Rule(
        ConflictingMetadataId, "Duplicate metadata", "Test '{0}' has duplicate or conflicting {1} metadata");
    private static readonly DiagnosticDescriptor InvalidValidationTarget = Rule(
        InvalidValidationTargetId, "Invalid validation target", "Validation target '{0}' must be a valid identifier");
    private static readonly DiagnosticDescriptor PreferCombinedMetadata = Rule(
        PreferCombinedMetadataId, "Combine test metadata", "Test '{0}' can use combined feature and requirement metadata");
    private static readonly DiagnosticDescriptor UnknownRequirement = Rule(
        UnknownRequirementId, "Unknown requirement", "Requirement '{0}' is not declared in an active or planned feature document");
    private static readonly DiagnosticDescriptor InvalidRequirementInventory = Rule(
        InvalidRequirementInventoryId, "Invalid requirement inventory", "Cannot read requirement inventory: {0}");

    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics =>
        ImmutableArray.Create(MissingFeature, InvalidFeature, InvalidRequirement, ConflictingMetadata,
            InvalidValidationTarget, PreferCombinedMetadata, UnknownRequirement, InvalidRequirementInventory);

    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            var inventory = RequirementInventory.Create(start.Options, start.CancellationToken);
            if (inventory.Error is not null)
            {
                start.RegisterCompilationEndAction(end =>
                    end.ReportDiagnostic(Diagnostic.Create(InvalidRequirementInventory, Location.None, inventory.Error)));
            }
            start.RegisterSymbolAction(symbol => AnalyzeMethod(symbol, inventory), SymbolKind.Method);
        });
    }

    private static DiagnosticDescriptor Rule(string id, string title, string message) =>
        new DiagnosticDescriptor(id, title, message, "Governance", DiagnosticSeverity.Warning, true);

    private static void AnalyzeMethod(SymbolAnalysisContext context, RequirementInventory inventory)
    {
        var method = (IMethodSymbol)context.Symbol;
        if (method.MethodKind != MethodKind.Ordinary ||
            !method.GetAttributes().Any(a => IsTest(a.AttributeClass)))
        {
            return;
        }

        var location = method.Locations.FirstOrDefault(l => l.IsInSource);
        if (location == null)
        {
            return;
        }

        var featureValues = new List<string>();
        var requirementValues = new List<string>();
        var targetValues = new List<string>();
        var metadataInvalid = false;
        foreach (var attribute in method.GetAttributes())
        {
            if (!MetadataAttributes.TryMetadata(attribute, out var key, out var value))
            {
                continue;
            }

            if (key == "Feature")
            {
                featureValues.Add(value);
            }
            else if (key == "Requirement")
            {
                requirementValues.Add(value);
            }
            else if (key == "ValidationTarget")
            {
                targetValues.Add(value);
            }
        }

        var implicitFeatures = requirementValues
            .Select(value => RequirementMetadata.TryParse(value, out var owner, out _) ? owner : null)
            .Where(owner => owner != null).Select(owner => owner!).ToArray();
        if (featureValues.Count == 0 && implicitFeatures.Length == 0)
        {
            context.ReportDiagnostic(Diagnostic.Create(MissingFeature, location, method.Name));
        }
        else
        {
            if (featureValues.Count != featureValues.Distinct(StringComparer.Ordinal).Count())
            {
                context.ReportDiagnostic(Diagnostic.Create(ConflictingMetadata, location, method.Name, "Feature"));
                metadataInvalid = true;
            }

            foreach (var feature in featureValues.Where(f => !ValidId(f, "FEAT-")))
            {
                context.ReportDiagnostic(Diagnostic.Create(InvalidFeature, location, feature));
                metadataInvalid = true;
            }
        }

        var owners = new HashSet<string>(featureValues.Where(feature => ValidId(feature, "FEAT-"))
            .Concat(implicitFeatures),
            StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var canCombine = false;
        foreach (var requirement in requirementValues)
        {
            string owner;
            string id;
            var combined = RequirementMetadata.HasOwner(requirement);
            var inventoryId = combined
                ? (RequirementMetadata.TryParse(requirement, out _, out var parsedId) ? parsedId : "")
                : requirement;
            if (inventory.IsAvailable && inventory.Error is null &&
                ValidId(inventoryId, "") && !inventory.Requirements.ContainsKey(inventoryId))
            {
                context.ReportDiagnostic(Diagnostic.Create(UnknownRequirement, location, inventoryId));
            }
            if (combined)
            {
                if (!RequirementMetadata.TryParse(requirement, out owner, out id))
                {
                    context.ReportDiagnostic(Diagnostic.Create(InvalidRequirement, location, requirement));
                    metadataInvalid = true;
                    continue;
                }
            }
            else
            {
                var matchingOwners = owners.Where(feature =>
                    requirement.StartsWith(feature + "-", StringComparison.Ordinal)).ToArray();
                if (matchingOwners.Length != 1)
                {
                    context.ReportDiagnostic(Diagnostic.Create(InvalidRequirement, location, requirement));
                    metadataInvalid = true;
                    continue;
                }
                owner = matchingOwners[0];
                id = requirement;
            }

            var validRequirement = !combined
                ? ValidId(id, owner + "-")
                : ValidId(id, "");
            if (!ValidId(owner, "FEAT-") || !validRequirement)
            {
                context.ReportDiagnostic(Diagnostic.Create(InvalidRequirement, location, requirement));
                metadataInvalid = true;
                continue;
            }
            if (!seen.Add(owner + "\0" + id))
            {
                context.ReportDiagnostic(Diagnostic.Create(ConflictingMetadata, location, method.Name, "Requirement"));
                metadataInvalid = true;
            }
            if (featureValues.Contains(owner, StringComparer.Ordinal))
            {
                canCombine = true;
            }
        }
        if (canCombine && !metadataInvalid)
        {
            context.ReportDiagnostic(Diagnostic.Create(PreferCombinedMetadata, location, method.Name));
        }
        seen.Clear();
        foreach (var target in targetValues)
        {
            if (!seen.Add(target))
            {
                context.ReportDiagnostic(Diagnostic.Create(ConflictingMetadata, location, method.Name, "ValidationTarget"));
            }
            if (target.Length > 128 || !ValidId(target, ""))
            {
                context.ReportDiagnostic(Diagnostic.Create(InvalidValidationTarget, location, target));
            }
        }
    }

    private static bool ValidId(string id, string prefix)
    {
        if (!id.StartsWith(prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var suffix = id.Substring(prefix.Length);
        return suffix.Length > 0 && IsAsciiAlphanumeric(suffix[0]) &&
            IsAsciiAlphanumeric(suffix[suffix.Length - 1]) &&
            suffix.All(c => c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' ||
                c >= '0' && c <= '9' || c == '-' || c == '_' || c == '.');
    }

    private static bool IsAsciiAlphanumeric(char c) =>
        c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9';

    private static bool IsTest(INamedTypeSymbol? type) =>
        MetadataAttributes.Derives(type, "Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute") ||
        MetadataAttributes.Derives(type, "Xunit.FactAttribute") ||
        MetadataAttributes.Derives(type, "NUnit.Framework.TestAttribute") ||
        MetadataAttributes.Derives(type, "NUnit.Framework.TestCaseAttribute") ||
        MetadataAttributes.Derives(type, "NUnit.Framework.TestCaseSourceAttribute") ||
        MetadataAttributes.Derives(type, "NUnit.Framework.TheoryAttribute");
}
