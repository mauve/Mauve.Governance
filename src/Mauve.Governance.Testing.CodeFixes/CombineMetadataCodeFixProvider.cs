using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Mauve.Governance.Metadata;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Mauve.Governance.Testing.Analyzers;

[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CombineMetadataCodeFixProvider)), Shared]
public sealed class CombineMetadataCodeFixProvider : CodeFixProvider
{
    public override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("MGTEST006");

    public override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var root = await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        var method = root?.FindNode(context.Span).FirstAncestorOrSelf<MethodDeclarationSyntax>();
        if (method is null || method.ContainsDirectives)
        {
            return;
        }

        var model = await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (model?.GetDeclaredSymbol(method, context.CancellationToken) is not IMethodSymbol symbol ||
            !TryGetChanges(symbol, method, out _, out _))
        {
            return;
        }

        context.RegisterCodeFix(CodeAction.Create("Combine feature and requirement metadata",
            token => FixAsync(context.Document, method, token), "CombineMetadata"), context.Diagnostics);
    }

    private static async Task<Document> FixAsync(Document document, MethodDeclarationSyntax method,
        CancellationToken cancellationToken)
    {
        var model = await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false);
        var root = await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false);
        if (model?.GetDeclaredSymbol(method, cancellationToken) is not IMethodSymbol symbol || root is null ||
            !TryGetChanges(symbol, method, out var changes, out var featureAttributes))
        {
            return document;
        }

        var additionalFiles = ImmutableArray.CreateBuilder<AdditionalText>();
        foreach (var additional in document.Project.AdditionalDocuments)
        {
            var text = await additional.GetTextAsync(cancellationToken).ConfigureAwait(false);
            additionalFiles.Add(new DocumentText(additional.FilePath ?? additional.Name, text));
        }
        var inventory = RequirementInventory.Create(new AnalyzerOptions(additionalFiles.ToImmutable()), cancellationToken);
        var removable = featureAttributes.Where(feature => changes.Any(change => change.Feature == feature.Feature))
            .Select(feature => feature.Syntax).ToArray();
        var annotatedMethod = method.TrackNodes(removable.Concat(changes.Select(change => change.Syntax)));
        var replacements = new Dictionary<AttributeSyntax, AttributeSyntax>();
        foreach (var change in changes)
        {
            var syntax = annotatedMethod.GetCurrentNode(change.Syntax)!;
            var arguments = syntax.ArgumentList!.Arguments;
            var title = change.Title;
            if (title.Length == 0 && inventory.Error is null &&
                inventory.Requirements.TryGetValue(change.Requirement, out var foundTitle) &&
                change.Feature.Length + 1 + change.Requirement.Length + 1 + foundTitle.Length <= 4096)
            {
                title = foundTitle;
            }
            var requirement = change.Requirement + (title.Length == 0 ? "" : " " + title);
            var value = change.Wrapper ? requirement : change.Feature + "/" + requirement;
            var valueExpression = SyntaxFactory.LiteralExpression(
                SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(value));
            SeparatedSyntaxList<AttributeArgumentSyntax> updated;
            if (change.Wrapper)
            {
                if (arguments.Count == 2)
                {
                    updated = arguments.Replace(arguments[1], arguments[1].WithExpression(
                        valueExpression.WithTriviaFrom(arguments[1].Expression)));
                }
                else
                {
                    var featureArgument = SyntaxFactory.AttributeArgument(
                        SyntaxFactory.LiteralExpression(SyntaxKind.StringLiteralExpression, SyntaxFactory.Literal(change.Feature)));
                    var requirementArgument = arguments[0].WithExpression(
                        valueExpression.WithTriviaFrom(arguments[0].Expression));
                    updated = SyntaxFactory.SeparatedList(new[] { featureArgument, requirementArgument });
                }
            }
            else
            {
                updated = arguments.Replace(arguments[1], arguments[1].WithExpression(
                    valueExpression.WithTriviaFrom(arguments[1].Expression)));
            }
            replacements.Add(syntax, syntax.WithArgumentList(syntax.ArgumentList.WithArguments(updated)));
        }

        var updatedMethod = annotatedMethod.ReplaceNodes(replacements.Keys, (original, _) => replacements[original]);
        var currentRemovable = removable.Select(original => updatedMethod.GetCurrentNode(original))
            .Where(attribute => attribute is not null).ToArray();
        var nodes = updatedMethod.AttributeLists.SelectMany(list =>
            list.Attributes.All(attribute => currentRemovable.Contains(attribute))
                ? new SyntaxNode[] { list }
                : list.Attributes.Where(attribute => currentRemovable.Contains(attribute)).Cast<SyntaxNode>())
            .ToArray();
        updatedMethod = updatedMethod.RemoveNodes(nodes, SyntaxRemoveOptions.KeepExteriorTrivia)!;
        return document.WithSyntaxRoot(root.ReplaceNode(method, updatedMethod));
    }

    private static bool TryGetChanges(IMethodSymbol symbol, MethodDeclarationSyntax method,
        out List<Change> changes, out List<FeatureEntry> features)
    {
        changes = new List<Change>();
        features = new List<FeatureEntry>();
        var requirements = new List<(AttributeSyntax Syntax, string Value, bool Wrapper)>();
        foreach (var attribute in symbol.GetAttributes())
        {
            if (!MetadataAttributes.TryMetadata(attribute, out var key, out var value) ||
                attribute.ApplicationSyntaxReference?.GetSyntax() is not AttributeSyntax syntax ||
                syntax.SyntaxTree != method.SyntaxTree || !method.Span.Contains(syntax.Span))
            {
                continue;
            }
            if (syntax.ArgumentList is null || syntax.ArgumentList.Arguments.Any(argument =>
                    argument.NameColon is not null || argument.NameEquals is not null))
            {
                return false;
            }
            if (key == "Feature")
            {
                if (syntax.Parent is AttributeListSyntax list &&
                    list.DescendantTrivia().Any(trivia => list.Span.Contains(trivia.Span) &&
                        (trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
                         trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))))
                {
                    return false;
                }
                features.Add(new FeatureEntry(syntax, value));
            }
            else if (key == "Requirement")
            {
                var wrapper = attribute.AttributeClass is not null &&
                    MetadataAttributes.IsGovernanceWrapper(attribute.AttributeClass, out _);
                if ((!wrapper && syntax.ArgumentList.Arguments.Count < 2) ||
                    syntax.ArgumentList.DescendantTrivia().Any(trivia =>
                        trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
                        trivia.IsKind(SyntaxKind.MultiLineCommentTrivia)))
                {
                    return false;
                }
                requirements.Add((syntax, value, wrapper));
            }
        }
        if (features.Select(feature => feature.Feature).Distinct(StringComparer.Ordinal).Count() != features.Count ||
            features.Any(feature => !RequirementMetadata.IsIdentifier(feature.Feature, "FEAT-")))
        {
            return false;
        }

        var owners = features.Select(feature => feature.Feature).Concat(requirements
            .Select(requirement => RequirementMetadata.TryParse(requirement.Value, out var owner, out _) ? owner : "")
            .Where(owner => owner.Length != 0)).Distinct(StringComparer.Ordinal).ToArray();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in requirements)
        {
            string owner;
            string id;
            if (RequirementMetadata.HasOwner(item.Value))
            {
                if (!RequirementMetadata.TryParse(item.Value, out owner, out id))
                {
                    return false;
                }
            }
            else
            {
                var matches = owners.Where(candidate => item.Value.StartsWith(candidate + "-", StringComparison.Ordinal))
                    .ToArray();
                if (matches.Length != 1 || !RequirementMetadata.IsIdentifier(item.Value, matches[0] + "-"))
                {
                    return false;
                }
                owner = matches[0];
                id = item.Value;
            }
            if (!seen.Add(owner + "\0" + id))
            {
                return false;
            }
            var space = item.Value.IndexOf(' ');
            var title = space < 0 ? "" : item.Value.Substring(space + 1);
            if (features.Any(feature => feature.Feature == owner))
            {
                if (id.Length > 128)
                {
                    return false;
                }
                changes.Add(new Change(item.Syntax, owner, id, title, item.Wrapper));
            }
        }
        var featureIds = new HashSet<string>(features.Select(feature => feature.Feature), StringComparer.Ordinal);
        return changes.Any(change => featureIds.Contains(change.Feature));
    }

    private sealed class Change(AttributeSyntax syntax, string feature, string requirement, string title, bool wrapper)
    {
        internal AttributeSyntax Syntax { get; } = syntax;
        internal string Feature { get; } = feature;
        internal string Requirement { get; } = requirement;
        internal string Title { get; } = title;
        internal bool Wrapper { get; } = wrapper;
    }

    private sealed class FeatureEntry(AttributeSyntax syntax, string feature)
    {
        internal AttributeSyntax Syntax { get; } = syntax;
        internal string Feature { get; } = feature;
    }

    private sealed class DocumentText(string path, SourceText text) : AdditionalText
    {
        public override string Path { get; } = path;
        public override SourceText GetText(CancellationToken cancellationToken = default) => text;
    }
}
