using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using Mauve.Governance.Metadata;

namespace Mauve.Governance.TestResults;

public sealed record TestObservation(
    string Id,
    string Name,
    string Feature,
    string[] Requirements,
    string Outcome)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? Features { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EvidenceRequirementLink[]? RequirementLinks { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? ValidationTargets { get; init; }

    /// <summary>
    /// The unnormalized runner-provided fully qualified test name from the governance TRX logger.
    /// This value alone does not establish source identity or test completeness.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RunnerFullyQualifiedName { get; init; }

    /// <summary>The runner's test assembly file name, without its path or extension.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RunnerAssemblyName { get; init; }

    /// <summary>The test adapter's runner-provided executor URI.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RunnerExecutorUri { get; init; }
}

public sealed record EvidenceRequirementLink(string Feature, string Requirement);

public sealed record ImportedRun(string Sha256, string RunId, TestObservation[] Tests)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ValidationTarget { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RunIssue[]? Issues { get; init; }
}

public sealed record RunIssue(string Kind, string Outcome, string Details);

public sealed record Verdict(
    string Id,
    string Status,
    int Passed,
    int Failed,
    int Other,
    int Skipped,
    int NotExecuted)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ValidationTarget { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int RunIssues { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int FailedRunIssues { get; init; }
}

public sealed record EvidenceReport(
    int SchemaVersion,
    ImportedRun[] Runs,
    Verdict[] Features,
    Verdict[] Requirements,
    Verdict[] Tests);

[JsonSerializable(typeof(EvidenceReport))]
internal sealed partial class EvidenceJsonContext : JsonSerializerContext;

public static class TrxEvidence
{
    private const long MaximumTrxBytes = 32 * 1024 * 1024;
    private const int MaximumResults = 100_000;
    private const int MaximumRuns = 1_000;
    private const int MaximumReportBytes = 64 * 1024 * 1024;

    /// <summary>An empty target-scoped schema-3 report for identity-bearing TRX imports.</summary>
    public static EvidenceReport EmptyIdentified { get; } = Build([]);

    public static EvidenceReport LoadReport(string path)
    {
        using var stream = OpenBounded(path, MaximumReportBytes);
        var report = JsonSerializer.Deserialize(stream, EvidenceJsonContext.Default.EvidenceReport)
            ?? throw new InvalidDataException("Governance report is empty.");
        if (report.SchemaVersion != 3 || report.Runs is null ||
            report.Runs.Length > MaximumRuns ||
            report.Runs.Any(static run => run is null || run.Sha256 is not { Length: 64 } ||
                run.RunId is null || run.Tests is null ||
                run.Tests.Length > MaximumResults ||
                run.Tests.Any(static test => test is null || test.Id is null ||
                    test.Name is null || test.Feature is null || test.Outcome is null ||
                    test.Requirements is null) ||
                run.Issues is { Length: > 64 } ||
                run.Issues?.Any(static issue => issue is null || issue.Kind is null ||
                    issue.Outcome is null || issue.Details is null) == true))
        {
            throw new InvalidDataException("Governance report schema is invalid.");
        }

        stream.Position = 0;
        using var document = JsonDocument.Parse(stream);
        RejectDuplicateFields(document.RootElement);

        var rebuilt = Build(report.Runs);
        if (JsonSerializer.Serialize(rebuilt, EvidenceJsonContext.Default.EvidenceReport) !=
            JsonSerializer.Serialize(report, EvidenceJsonContext.Default.EvidenceReport))
        {
            throw new InvalidDataException("Governance report observations or aggregates are inconsistent.");
        }

        return rebuilt;
    }

    private static void RejectDuplicateFields(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw new InvalidDataException("Identified evidence contains duplicate JSON fields.");
                RejectDuplicateFields(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray()) RejectDuplicateFields(child);
        }
    }

    /// <summary>Import a governance-logger TRX with its runner identity into a schema-3 report.</summary>
    public static EvidenceReport AddIdentifiedTrx(EvidenceReport existing, string path, string validationTarget)
    {
        if (validationTarget is null || !ValidIdSuffix(validationTarget.AsSpan()))
        {
            throw new InvalidDataException("A valid validation target is required.");
        }
        return AddTrxCore(existing, path, validationTarget);
    }

    private static EvidenceReport AddTrxCore(
        EvidenceReport existing, string path, string validationTarget)
    {
        if (existing.SchemaVersion != 3)
        {
            throw new InvalidDataException(
                "Evidence report must use schema 3; reimport governance-logger TRX files.");
        }
        using var stream = OpenBounded(path, MaximumTrxBytes);
        var hash = Convert.ToHexString(SHA256.HashData(stream));
        var duplicate = existing.Runs.FirstOrDefault(run => run.Sha256 == hash);
        if (duplicate is not null)
        {
            if (duplicate.ValidationTarget != validationTarget)
            {
                throw new InvalidDataException("TRX was already imported for a different validation target.");
            }
            return existing;
        }

        if (existing.Runs.Length >= MaximumRuns)
        {
            throw new InvalidDataException("Governance report exceeds the run limit.");
        }

        stream.Position = 0;
        var run = Parse(stream, hash, validationTarget);
        if (existing.Runs.Any(previous => previous.RunId == run.RunId))
        {
            throw new InvalidDataException("TRX run id was already imported with different content.");
        }

        return Build([..existing.Runs, run]);
    }

    public static void Save(EvidenceReport report, string path)
    {
        var destination = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".governance-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, report, EvidenceJsonContext.Default.EvidenceReport);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, destination, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    private static FileStream OpenBounded(string path, long maximum)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length <= maximum)
        {
            return stream;
        }

        stream.Dispose();
        throw new InvalidDataException($"Input exceeds the {maximum}-byte limit.");
    }

    private static ImportedRun Parse(Stream stream, string hash, string validationTarget)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumTrxBytes,
            MaxCharactersFromEntities = 0,
            IgnoreComments = true
        });
        var definitions = new Dictionary<string, (string Name, string Feature, string[] Requirements,
            string[] Features, EvidenceRequirementLink[] RequirementLinks, string[] Targets,
            string? Identity, string? Assembly, string? Executor)>(
            StringComparer.Ordinal);
        var results = new List<(string Id, string Name, string Outcome)>();
        var issues = new List<RunIssue>();
        string? runId = null;
        var inDefinitions = false;
        var inResults = false;
        var inResultSummary = false;
        var inRunInfos = false;

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == 1)
            {
                inDefinitions = false;
                inResults = false;
                inResultSummary = false;
            }
            else if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == 2)
            {
                inRunInfos = false;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (reader.Depth == 0 && reader.LocalName == "TestRun")
            {
                runId = Required(reader.GetAttribute("id"), "TRX run id");
                if (reader.GetAttribute("name") != "Mauve Governance test run")
                {
                    throw new InvalidDataException("Identified evidence requires a governance-logger TRX.");
                }
                continue;
            }

            if (reader.Depth == 1)
            {
                inDefinitions = reader.LocalName == "TestDefinitions";
                inResults = reader.LocalName == "Results";
                inResultSummary = reader.LocalName == "ResultSummary";
                continue;
            }

            if (inResultSummary && reader.Depth == 2 && reader.LocalName == "RunInfos")
            {
                inRunInfos = true;
                continue;
            }

            if (inRunInfos && reader.Depth == 3 && reader.LocalName == "RunInfo" &&
                reader.GetAttribute("outcome") is { } issueOutcome &&
                issueOutcome is "Error" or "Failed" or "Aborted" or "Canceled")
            {
                var kind = reader.GetAttribute("kind") ?? "test-run-completion";
                if (kind is not ("assembly-cleanup" or "test-run-completion"))
                {
                    throw new InvalidDataException("TRX has an unknown run-issue kind.");
                }
                using var subtree = reader.ReadSubtree();
                var details = ReadRunIssueDetails(subtree);
                var outcome = issueOutcome switch
                {
                    "Error" or "Failed" => "Failed",
                    "Aborted" => "Aborted",
                    _ => "Canceled"
                };
                issues.Add(new RunIssue(kind, outcome, details));
                if (issues.Count > 64)
                {
                    throw new InvalidDataException("TRX exceeds the run-issue limit.");
                }
                continue;
            }

            if (inDefinitions && reader.Depth == 2 && reader.LocalName == "UnitTest" &&
                reader.GetAttribute("id") is { } id)
            {
                if (definitions.Count >= MaximumResults)
                {
                    throw new InvalidDataException("TRX exceeds the test-definition limit.");
                }

                id = Required(id, "TRX test id");
                var name = Required(reader.GetAttribute("name"), "TRX test name");
                using var subtree = reader.ReadSubtree();
                var metadata = ReadMetadata(subtree);
                if (!definitions.TryAdd(id, (name, metadata.Feature, metadata.Requirements,
                    metadata.Features, metadata.RequirementLinks, metadata.Targets, metadata.Identity,
                    metadata.Assembly, metadata.Executor)))
                {
                    throw new InvalidDataException("Duplicate TRX test definition.");
                }
            }
            else if (inResults && reader.Depth == 2 && reader.LocalName == "UnitTestResult")
            {
                if (results.Count >= MaximumResults)
                {
                    throw new InvalidDataException("TRX exceeds the test-result limit.");
                }

                results.Add((
                    Required(reader.GetAttribute("testId"), "TRX result testId"),
                    Required(reader.GetAttribute("testName"), "TRX result testName"),
                    Required(reader.GetAttribute("outcome"), "TRX result outcome")));
            }
        }

        if (runId is null || results.Count == 0 && issues.Count == 0)
        {
            throw new InvalidDataException("TRX must have a TestRun id and at least one test result or run issue.");
        }

        var observations = results.Select(result =>
        {
            if (!definitions.TryGetValue(result.Id, out var definition) ||
                definition.Name != result.Name)
            {
                throw new InvalidDataException("TRX result has no matching test definition.");
            }

            return new TestObservation(
                result.Id, result.Name, definition.Feature, definition.Requirements, result.Outcome)
                {
                    Features = definition.Features,
                    RequirementLinks = definition.RequirementLinks,
                    ValidationTargets = definition.Targets,
                    RunnerFullyQualifiedName = definition.Identity,
                    RunnerAssemblyName = definition.Assembly,
                    RunnerExecutorUri = definition.Executor
                };
        }).ToArray();
        return new ImportedRun(hash, runId, observations)
        {
            ValidationTarget = validationTarget,
            Issues = issues.Count == 0 ? null : issues.ToArray()
        };
    }

    private static string ReadRunIssueDetails(XmlReader reader)
    {
        string? details = null;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "Text")
            {
                details = reader.ReadElementContentAsString();
                break;
            }
        }

        return details is { Length: > 0 and <= 4096 }
            ? details
            : throw new InvalidDataException("TRX run issue has missing or oversized details.");
    }

    private static (string Feature, string[] Requirements, string[] Features,
        EvidenceRequirementLink[] RequirementLinks, string[] Targets, string? Identity,
        string? Assembly, string? Executor) ReadMetadata(XmlReader subtree)
    {
        var properties = new List<(string? Name, string? Value)>();
        string? identity = null;
        string? assembly = null;
        string? executor = null;
        var methodSeen = false;
        while (subtree.Read())
        {
            if (subtree.Depth > 64)
            {
                throw new InvalidDataException("TRX test definition exceeds the XML nesting limit.");
            }

            if (subtree.NodeType == XmlNodeType.Element &&
                subtree.Depth == 1 && subtree.LocalName == "TestMethod")
            {
                if (methodSeen)
                {
                    throw new InvalidDataException("Duplicate TRX test method identity.");
                }
                methodSeen = true;
                identity = Required(subtree.GetAttribute("className"), "TRX runner identity");
                var codeBase = subtree.GetAttribute("codeBase");
                var adapter = subtree.GetAttribute("adapterTypeName");
                if (codeBase is not null)
                {
                    codeBase = Required(codeBase, "TRX runner source");
                    var sourceName = codeBase[(Math.Max(codeBase.LastIndexOf('/'), codeBase.LastIndexOf('\\')) + 1)..];
                    assembly = sourceName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
                        sourceName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? sourceName[..^4] : sourceName;
                    assembly = Required(assembly, "TRX runner assembly name");
                }
                if (adapter is not null) executor = Required(adapter, "TRX executor URI");
            }

            if (subtree.NodeType != XmlNodeType.Element ||
                subtree.LocalName is not ("Property" or "TestProperty" or "Trait"))
            {
                continue;
            }

            if (properties.Count >= 64)
            {
                throw new InvalidDataException("TRX test definition exceeds the metadata limit.");
            }

            var name = subtree.GetAttribute("Name") ?? subtree.GetAttribute("name");
            var value = subtree.GetAttribute("Value") ?? subtree.GetAttribute("value");
            if (subtree.LocalName == "Property" && name is null && value is null)
            {
                using var property = subtree.ReadSubtree();
                if (property.Read())
                {
                    while (property.Read())
                    {
                        if (property.Depth > 64)
                        {
                            throw new InvalidDataException("TRX test property exceeds the XML nesting limit.");
                        }
                        if (property.Depth != 1 || property.NodeType != XmlNodeType.Element)
                        {
                            continue;
                        }
                        if (property.LocalName == "Key")
                        {
                            if (name is not null)
                            {
                                throw new InvalidDataException("Duplicate TRX test property key.");
                            }
                            name = property.ReadElementContentAsString();
                        }
                        if (property.NodeType == XmlNodeType.Element &&
                            property.Depth == 1 && property.LocalName == "Value")
                        {
                            if (value is not null)
                            {
                                throw new InvalidDataException("Duplicate TRX test property value.");
                            }
                            value = property.ReadElementContentAsString();
                        }
                    }
                }
            }
            if (name?.Length > 4096 || value?.Length > 4096)
            {
                throw new InvalidDataException("TRX test property exceeds the metadata size limit.");
            }
            properties.Add((name, value));
        }

        var features = properties.Where(static item => item.Name == "Feature")
            .Select(static item => item.Value).ToArray();
        if (features.Any(static feature => !IsFeature(feature)) ||
            features.Distinct(StringComparer.Ordinal).Count() != features.Length)
        {
            throw new InvalidDataException("TRX test needs one or more distinct valid Feature properties.");
        }

        var requirements = properties.Where(static item => item.Name == "Requirement")
            .Select(static item => item.Value)
            .ToArray();
        var featureIds = features.Select(static feature => feature!)
            .Concat(requirements.Where(static value => value is not null)
                .Select(static value => RequirementMetadata.TryParse(value!, out var owner, out _) ? owner : null)
                .Where(static owner => owner is not null).Select(static owner => owner!))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        if (featureIds.Length == 0)
        {
            throw new InvalidDataException("TRX test needs a valid Feature or combined Requirement property.");
        }
        var links = new List<EvidenceRequirementLink>();
        foreach (var value in requirements)
        {
            if (value is null)
            {
                throw new InvalidDataException("TRX test has an invalid Requirement property.");
            }

            string feature;
            string requirement;
            if (RequirementMetadata.HasOwner(value))
            {
                if (!RequirementMetadata.TryParse(value, out feature, out requirement) || !IsFeature(feature) ||
                    !IsIdentifier(requirement))
                {
                    throw new InvalidDataException($"TRX test has invalid Requirement link '{value}'.");
                }
            }
            else
            {
                requirement = value;
                var matchingFeatures = featureIds.Where(item => IsRequirement(value, item)).ToArray();
                if (matchingFeatures.Length != 1)
                {
                    throw new InvalidDataException($"TRX test has ambiguous legacy Requirement '{value}'.");
                }
                feature = matchingFeatures[0];
            }
            links.Add(new(feature, requirement));
        }

        if (links.Select(static link => (link.Feature, link.Requirement)).Distinct().Count() != links.Count)
        {
            throw new InvalidDataException("TRX test has duplicate Requirement links.");
        }

        var targets = properties.Where(static item => item.Name == "ValidationTarget")
            .Select(static item => item.Value).ToArray();
        if (targets.Any(static target => target is null || !ValidIdSuffix(target.AsSpan())) ||
            targets.Distinct(StringComparer.Ordinal).Count() != targets.Length)
        {
            throw new InvalidDataException("TRX test has invalid or duplicate validation target properties.");
        }
        if (identity is null)
        {
            throw new InvalidDataException("TRX test definition has no runner identity.");
        }
        var sortedLinks = links.OrderBy(static link => link.Feature, StringComparer.Ordinal)
            .ThenBy(static link => link.Requirement, StringComparer.Ordinal).ToArray();
        return (featureIds[0], sortedLinks.Select(static link => link.Requirement)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
            featureIds, sortedLinks,
            targets.Select(static item => item!).Order(StringComparer.Ordinal).ToArray(), identity, assembly, executor);
    }

    private static bool IsFeature(string? value) =>
        value is not null && value.StartsWith("FEAT-", StringComparison.Ordinal) &&
        ValidIdSuffix(value.AsSpan(5));

    private static bool IsRequirement(string value, string feature) =>
        value.StartsWith(feature + "-", StringComparison.Ordinal) &&
        ValidIdSuffix(value.AsSpan(feature.Length + 1));

    private static bool IsIdentifier(string value) =>
        ValidIdSuffix(value.AsSpan());

    private static bool ValidIdSuffix(ReadOnlySpan<char> suffix)
    {
        if (suffix.Length is < 1 or > 128 ||
            !AsciiAlphanumeric(suffix[0]) || !AsciiAlphanumeric(suffix[^1]))
        {
            return false;
        }

        foreach (var character in suffix)
        {
            if (!AsciiAlphanumeric(character) && character is not ('-' or '_' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AsciiAlphanumeric(char value) =>
        value is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z';

    private static string Required(string? value, string field) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 4096
            ? value
            : throw new InvalidDataException($"Missing or oversized {field}.");

    private static EvidenceReport Build(ImportedRun[] runs)
    {
        var sorted = runs.OrderBy(static run => run.Sha256, StringComparer.Ordinal).ToArray();
        if (sorted.Select(static run => run.Sha256).Distinct(StringComparer.Ordinal).Count() != sorted.Length)
        {
            throw new InvalidDataException("Governance report contains duplicate TRX imports.");
        }
        if (sorted.Select(static run => run.RunId).Distinct(StringComparer.Ordinal).Count() != sorted.Length)
        {
            throw new InvalidDataException("Governance report contains duplicate run ids.");
        }

        var features = new Dictionary<(string? Target, string Id), Counter>();
        var requirements = new Dictionary<(string? Target, string Id), Counter>();
        var tests = new Dictionary<(string? Target, string Id), Counter>();
        foreach (var run in sorted)
        {
            var validationTarget = run.ValidationTarget;
            if (run.Sha256.Length != 64 || !run.Sha256.All(Uri.IsHexDigit) ||
                run.Sha256 != run.Sha256.ToUpperInvariant() ||
                string.IsNullOrWhiteSpace(run.RunId) || run.Tests.Length > MaximumResults ||
                validationTarget is null || !ValidIdSuffix(validationTarget.AsSpan()) ||
                run.Issues is { Length: > 64 } ||
                run.Issues?.Any(static issue => issue is null ||
                    issue.Kind is not ("assembly-cleanup" or "test-run-completion") ||
                    issue.Outcome is not ("Failed" or "Aborted" or "Canceled") ||
                    issue.Details is not { Length: > 0 and <= 4096 }) == true)
            {
                throw new InvalidDataException("Governance report has an invalid run.");
            }

            foreach (var test in run.Tests)
            {
                var validationTargets = test.ValidationTargets;
                var runnerIdentity = test.RunnerFullyQualifiedName;
                var testFeatures = TestFeatures(test);
                var requirementLinks = TestLinks(test);
                var linkedRequirements = requirementLinks.Select(static link => link.Requirement)
                    .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                if (!IsFeature(test.Feature) || testFeatures.Length == 0 ||
                    testFeatures.Any(feature => !IsFeature(feature)) ||
                    testFeatures.Distinct(StringComparer.Ordinal).Count() != testFeatures.Length ||
                    !testFeatures.Contains(test.Feature, StringComparer.Ordinal) ||
                    requirementLinks.Any(link => !testFeatures.Contains(link.Feature, StringComparer.Ordinal) ||
                        !IsIdentifier(link.Requirement)) ||
                    requirementLinks.Select(link => (link.Feature, link.Requirement)).Distinct().Count() !=
                        requirementLinks.Length ||
                    test.RequirementLinks is null &&
                        test.Requirements.Any(requirement => !IsRequirement(requirement, test.Feature)) ||
                    test.RequirementLinks is not null &&
                        !test.Requirements.Order(StringComparer.Ordinal)
                            .SequenceEqual(linkedRequirements, StringComparer.Ordinal) ||
                    test.Requirements.Distinct(StringComparer.Ordinal).Count() != test.Requirements.Length ||
                    string.IsNullOrWhiteSpace(test.Id) || test.Id.Length > 4096 ||
                    string.IsNullOrWhiteSpace(test.Name) || test.Name.Length > 4096 ||
                    string.IsNullOrWhiteSpace(test.Outcome) || test.Outcome.Length > 4096 ||
                    validationTargets is null ||
                    validationTargets.Any(static target => target is null ||
                            !ValidIdSuffix(target.AsSpan())) ||
                    validationTargets.Distinct(StringComparer.Ordinal).Count() != validationTargets.Length ||
                    !validationTargets.SequenceEqual(validationTargets.Order(StringComparer.Ordinal)) ||
                    string.IsNullOrWhiteSpace(runnerIdentity) || runnerIdentity.Length > 4096 ||
                    test.RunnerAssemblyName is not null && (string.IsNullOrWhiteSpace(test.RunnerAssemblyName) ||
                        test.RunnerAssemblyName.Length > 4096 || test.RunnerAssemblyName.Contains('/') ||
                        test.RunnerAssemblyName.Contains('\\')) ||
                    test.RunnerExecutorUri is not null && (string.IsNullOrWhiteSpace(test.RunnerExecutorUri) ||
                        test.RunnerExecutorUri.Length > 4096))
                {
                    throw new InvalidDataException("Governance report has an invalid test observation.");
                }

                var creditsCoverage = validationTargets.Length == 0 ||
                    validationTargets.Contains(validationTarget, StringComparer.Ordinal);
                foreach (var feature in testFeatures)
                {
                    Add(features, (validationTarget, feature), test.Outcome, creditsCoverage);
                }
                foreach (var link in requirementLinks)
                {
                    Add(requirements, (validationTarget, link.Requirement), test.Outcome, creditsCoverage);
                }

                Add(tests, (validationTarget, test.Feature + "/" + test.Id), test.Outcome, creditsCoverage);
            }

            foreach (var issue in run.Issues ?? [])
            {
                foreach (var feature in run.Tests.SelectMany(TestFeatures)
                    .Distinct(StringComparer.Ordinal))
                {
                    AddIssue(features, (validationTarget, feature), issue.Outcome);
                }
                foreach (var requirement in run.Tests.SelectMany(TestLinks)
                    .Select(static link => link.Requirement)
                    .Distinct(StringComparer.Ordinal))
                {
                    AddIssue(requirements, (validationTarget, requirement), issue.Outcome);
                }
            }
        }

        return new EvidenceReport(3, sorted,
            Verdicts(features), Verdicts(requirements), Verdicts(tests));
    }

    private static string[] TestFeatures(TestObservation test) =>
        test.Features ?? [test.Feature];

    private static EvidenceRequirementLink[] TestLinks(TestObservation test) =>
        test.RequirementLinks ?? test.Requirements.Select(requirement =>
            new EvidenceRequirementLink(test.Feature, requirement)).ToArray();

    private static void Add(Dictionary<(string? Target, string Id), Counter> counters,
        (string? Target, string Id) key, string outcome, bool creditsCoverage)
    {
        if (!counters.TryGetValue(key, out var counter))
        {
            counter = new Counter();
            counters.Add(key, counter);
        }

        switch (outcome)
        {
            case "Passed": if (creditsCoverage) counter.Passed++; break;
            case "Failed": counter.Failed++; break;
            case "Skipped": counter.Skipped++; break;
            case "NotExecuted": counter.NotExecuted++; break;
            default: counter.Other++; break;
        }
    }

    private static void AddIssue(Dictionary<(string? Target, string Id), Counter> counters,
        (string? Target, string Id) key, string outcome)
    {
        if (!counters.TryGetValue(key, out var counter))
        {
            counter = new Counter();
            counters.Add(key, counter);
        }

        counter.RunIssues++;
        if (outcome == "Failed")
        {
            counter.FailedRunIssues++;
        }
        else
        {
            counter.OtherRunIssues++;
        }
    }

    private static Verdict[] Verdicts(Dictionary<(string? Target, string Id), Counter> counters) =>
        counters.OrderBy(static item => item.Key.Target, StringComparer.Ordinal)
            .ThenBy(static item => item.Key.Id, StringComparer.Ordinal)
            .Select(static item =>
            {
                var c = item.Value;
                var failed = c.Failed + c.FailedRunIssues;
                var other = c.Other + c.OtherRunIssues;
                var status = c.Passed > 0 && failed > 0 ? "Mixed"
                    : failed > 0 ? "Failed"
                    : other > 0 ? "Indeterminate"
                    : c.Passed > 0 ? "Passed" : "NotObserved";
                return new Verdict(item.Key.Id, status, c.Passed, c.Failed, c.Other,
                    c.Skipped, c.NotExecuted)
                {
                    ValidationTarget = item.Key.Target,
                    RunIssues = c.RunIssues,
                    FailedRunIssues = c.FailedRunIssues
                };
            }).ToArray();

    private sealed class Counter
    {
        public int Passed;
        public int Failed;
        public int Other;
        public int Skipped;
        public int NotExecuted;
        public int RunIssues;
        public int FailedRunIssues;
        public int OtherRunIssues;
    }
}
