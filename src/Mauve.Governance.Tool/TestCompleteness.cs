using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using Mauve.Governance.TestResults;
using Mauve.Governance.Traceability;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Mauve.Governance.Tool;

internal sealed record MatchedTestObservation(TestObservation Test, string RunId);
internal sealed record TestCompleteness(
    string Completeness, string[] ExpectedTests, string[] ObservedTests,
    string[] MissingTests, string[] DynamicTests, string[] UnmatchedObservations);

internal static class TestCompletenessEvaluator
{
    internal static void ValidateIdentities(TraceabilityReport traceability)
    {
        var duplicate = traceability.Tests.GroupBy(MethodIdentity, StringComparer.Ordinal)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidDataException("Source tests have an ambiguous runner identity.");
        }
    }

    internal static TestCompleteness Evaluate(
        IEnumerable<TraceabilityTest> source, string requirement, string target,
        IReadOnlyList<MatchedTestObservation> observations)
    {
        var tests = source.Where(test => SourceLinks(test).Any(link => link.Requirement == requirement) &&
                (test.ValidationTargets.Count == 0 || test.ValidationTargets.Contains(target, StringComparer.Ordinal)))
            .OrderBy(test => test.Id, StringComparer.Ordinal).ToArray();
        if ((long)tests.Length * observations.Count > 10_000_000)
            throw new InvalidDataException("Test completeness exceeds the identity comparison limit.");
        var expected = new SortedSet<string>(StringComparer.Ordinal);
        var observed = new SortedSet<string>(StringComparer.Ordinal);
        var dynamicTests = new SortedSet<string>(StringComparer.Ordinal);
        var matched = new HashSet<MatchedTestObservation>();
        long caseComparisons = 0;
        foreach (var test in tests)
        {
            var candidates = observations.Where(item =>
                EvidenceFeatures(item.Test).SequenceEqual(SourceFeatures(test), StringComparer.Ordinal) &&
                EvidenceLinks(item.Test).Select(link => (link.Feature, link.Requirement))
                    .SequenceEqual(SourceLinks(test).Select(link => (link.Feature, link.Requirement))) &&
                item.Test.ValidationTargets is not null &&
                item.Test.ValidationTargets.SequenceEqual(test.ValidationTargets, StringComparer.Ordinal) &&
                MatchesMethod(test, item.Test.RunnerFullyQualifiedName)).ToArray();
            foreach (var item in candidates) matched.Add(item);

            var hasDynamicData = test.Cases.Any(item => item.Kind is "DynamicSource" or "Undetermined");
            var usable = candidates.Where(item =>
                item.Test.ValidationTargets!.Length == 0 ||
                item.Test.ValidationTargets.Contains(target, StringComparer.Ordinal))
                .Where(item => item.Test.Outcome is not ("Skipped" or "NotExecuted")).ToArray();
            caseComparisons += (long)test.Cases.Count * usable.Length;
            if (caseComparisons > 10_000_000)
                throw new InvalidDataException("Test completeness exceeds the case comparison limit.");
            var observedInline = new HashSet<string>(StringComparer.Ordinal);
            if (!hasDynamicData)
            {
                foreach (var item in usable)
                {
                    var matchingCases = test.Cases.Where(testCase => testCase.Kind == "Inline" &&
                        MatchesInline(test, testCase, item.Test)).Take(2).ToArray();
                    if (matchingCases.Length == 1) observedInline.Add(matchingCases[0].Id);
                }
            }
            foreach (var testCase in test.Cases)
            {
                expected.Add(testCase.Id);
                if (testCase.Kind is "DynamicSource" or "Undetermined")
                {
                    dynamicTests.Add(testCase.Id);
                }
                if (testCase.Kind is "Method" or "DynamicSource" or "Undetermined")
                {
                    if (usable.Length > 0) observed.Add(testCase.Id);
                }
                else if (testCase.Kind == "Inline" && observedInline.Contains(testCase.Id))
                {
                    observed.Add(testCase.Id);
                }
            }
        }

        var missing = expected.Except(observed, StringComparer.Ordinal).ToArray();
        var completeness = expected.Count == 0 ? "NotApplicable" : observed.Count == 0 ? "None"
            : missing.Length == 0 ? "Complete" : "Partial";
        var unmatched = observations.Where(item => !matched.Contains(item))
            .Select(item => item.RunId + "/" + item.Test.Id + ":" + item.Test.Name)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        return new(completeness, expected.ToArray(), observed.ToArray(), missing,
            dynamicTests.ToArray(), unmatched);
    }

    private static string MethodIdentity(TraceabilityTest test)
    {
        var index = test.Id.IndexOf('(');
        if (index < 0)
        {
            throw new InvalidDataException("Source test has an invalid identity.");
        }

        return test.Id[..index];
    }

    private static string[] SourceFeatures(TraceabilityTest test) =>
        test.Features.Count == 0
            ? test.Feature is null ? [] : [test.Feature]
            : test.Features.ToArray();

    private static TraceabilityRequirementLink[] SourceLinks(TraceabilityTest test) =>
        test.RequirementLinks.Count == 0
            ? test.Feature is null ? [] : test.Requirements.Select(requirement =>
                new TraceabilityRequirementLink(test.Feature, requirement)).ToArray()
            : test.RequirementLinks.ToArray();

    private static string[] EvidenceFeatures(TestObservation test) =>
        test.Features ?? [test.Feature];

    private static EvidenceRequirementLink[] EvidenceLinks(TestObservation test) =>
        test.RequirementLinks ?? test.Requirements.Select(requirement =>
            new EvidenceRequirementLink(test.Feature, requirement)).ToArray();

    private static bool MatchesMethod(TraceabilityTest test, string? runner)
    {
        var method = MethodIdentity(test);
        return runner == method ||
            test.Framework == "NUnit" && runner is not null &&
            runner.StartsWith(method + "(", StringComparison.Ordinal) && runner.EndsWith(')');
    }

    private static bool MatchesInline(TraceabilityTest test, TraceabilityCase testCase, TestObservation observation)
    {
        if (MatchesXunitV2StringId(test, testCase, observation)) return true;
        var values = new List<string>();
        if (testCase.Arguments.Count > 64) return false;
        foreach (var argument in testCase.Arguments)
        {
            if (argument.Length > 4096) return false;
            if (argument == "true") values.Add("True");
            else if (argument == "false") values.Add("False");
            else if (Regex.IsMatch(argument, @"^-?(0|[1-9][0-9]*)$", RegexOptions.CultureInvariant))
                values.Add(argument);
            else if (test.Framework == "xUnit v2/v3" && argument == "null")
                values.Add("null");
            else if (test.Framework == "xUnit v2/v3" && XunitString(argument) is { } rendered)
                values.Add(rendered);
            else return false;
        }
        var identity = MethodIdentity(test);
        var method = identity[(identity.LastIndexOf('.') + 1)..];
        var joined = string.Join(", ", values);
        return test.Framework switch
        {
            "MSTest" => observation.Name == method + " (" + joined + ")",
            "NUnit" => observation.RunnerFullyQualifiedName == identity + "(" + joined + ")" &&
                observation.Name == method + "(" + joined + ")",
            "xUnit v2/v3" => Regex.IsMatch(observation.Name,
                "^" + Regex.Escape(identity) + @"\(" +
                string.Join(", ", values.Select(value => @"[A-Za-z_][A-Za-z0-9_]*: " + Regex.Escape(value))) +
                @"\)$", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking),
            _ => false
        };
    }

    private static bool MatchesXunitV2StringId(
        TraceabilityTest test, TraceabilityCase testCase, TestObservation observation)
    {
        const string executor = "executor://xunit/VsTestRunner3/netcore/";
        if (test.Framework != "xUnit v2/v3" || !test.Id.EndsWith("(string)", StringComparison.Ordinal) ||
            testCase.Arguments.Count != 1 || testCase.Arguments[0].Length > 4096 ||
            observation.RunnerAssemblyName is null || observation.RunnerExecutorUri != executor ||
            !Guid.TryParse(observation.Id, out var observedId) ||
            SyntaxFactory.ParseExpression(testCase.Arguments[0]) is not LiteralExpressionSyntax literal ||
            !literal.IsKind(SyntaxKind.StringLiteralExpression) || literal.ContainsDiagnostics)
            return false;
        if (literal.Token.ValueText.Any(character => character > 126 ||
            character < 32 && character is not ('\n' or '\r' or '\t'))) return false;

        // This reproduces the v2 case ID and VSTest GUID, not an integrity or authentication hash.
        // Incompatible runner formats fail to match and remain unobserved.
        static string Base64(string value) => Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
        var serialized = string.Join('\n',
            "ElementType:System.String:" + Base64("System.Object"),
            "Rank:System.Int32:1", "TotalLength:System.Int32:1", "Length0:System.Int32:1",
            "LowerBound0:System.Int32:0", "Item0:System.String:" + Base64(literal.Token.ValueText));
        var method = MethodIdentity(test);
        var separator = method.LastIndexOf('.');
        if (separator <= 0) return false;
        var parts = new[] { observation.RunnerAssemblyName, method[..separator], method[(separator + 1)..],
            "System.Object[]:" + Base64(serialized) };
        var caseId = Convert.ToHexStringLower(SHA1.HashData(
            Encoding.UTF8.GetBytes(string.Concat(parts.Select(part => part + "\0")))));
        var runnerHash = SHA1.HashData(Encoding.Unicode.GetBytes(executor + caseId));
        return new Guid(runnerHash.AsSpan(0, 16)) == observedId;
    }

    private static string? XunitString(string expression)
    {
        if (SyntaxFactory.ParseExpression(expression) is not LiteralExpressionSyntax literal ||
            !literal.IsKind(SyntaxKind.StringLiteralExpression) || literal.ContainsDiagnostics)
            return null;
        var value = literal.Token.ValueText;
        if (value.Length > 49 || value.Any(character => character > 126 ||
            character < 32 && character is not ('\n' or '\r' or '\t'))) return null;
        var result = new System.Text.StringBuilder("\"");
        foreach (var character in value)
        {
            result.Append(character switch
            {
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\\' => "\\\\",
                '"' => "\\\"",
                _ => character.ToString()
            });
        }
        return result.Append('"').ToString();
    }
}
