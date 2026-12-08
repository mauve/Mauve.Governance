using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;

namespace Mauve.Governance.TestResults;

public sealed record TestObservation(
    string Id,
    string Name,
    string Feature,
    string[] Requirements,
    string Outcome)
{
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

    public static EvidenceReport Empty { get; } = Build([]);
    public static EvidenceReport EmptyTargeted { get; } = Build([], 2);
    /// <summary>An empty target-scoped schema-3 report for identity-bearing TRX imports.</summary>
    public static EvidenceReport EmptyIdentified { get; } = Build([], 3);

    public static EvidenceReport LoadReport(string path)
    {
        using var stream = OpenBounded(path, MaximumReportBytes);
        var report = JsonSerializer.Deserialize(stream, EvidenceJsonContext.Default.EvidenceReport)
            ?? throw new InvalidDataException("Governance report is empty.");
        if (report.SchemaVersion is not (1 or 2 or 3) || report.Runs is null ||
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

        if (report.SchemaVersion == 3)
        {
            stream.Position = 0;
            using var document = JsonDocument.Parse(stream);
            RejectDuplicateFields(document.RootElement);
        }

        var rebuilt = Build(report.Runs, report.SchemaVersion);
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

    public static EvidenceReport AddTrx(EvidenceReport existing, string path)
        => AddTrxCore(existing, path, null, 1);

    public static EvidenceReport AddTrx(EvidenceReport existing, string path, string validationTarget)
    {
        if (validationTarget is null || !ValidIdSuffix(validationTarget.AsSpan()))
        {
            throw new InvalidDataException("A valid validation target is required.");
        }
        return AddTrxCore(existing, path, validationTarget, 2);
    }

    /// <summary>Import a governance-logger TRX with its runner identity into a schema-3 report.</summary>
    public static EvidenceReport AddIdentifiedTrx(EvidenceReport existing, string path, string validationTarget)
    {
        if (validationTarget is null || !ValidIdSuffix(validationTarget.AsSpan()))
        {
            throw new InvalidDataException("A valid validation target is required.");
        }
        return AddTrxCore(existing, path, validationTarget, 3);
    }

    private static EvidenceReport AddTrxCore(
        EvidenceReport existing, string path, string? validationTarget, int schemaVersion)
    {
        if (existing.SchemaVersion != schemaVersion)
        {
            throw new InvalidDataException("Evidence report schema does not match the import mode.");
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
        var run = Parse(stream, hash, validationTarget, schemaVersion == 3);
        if (existing.Runs.Any(previous => previous.RunId == run.RunId))
        {
            throw new InvalidDataException("TRX run id was already imported with different content.");
        }

        return Build([..existing.Runs, run], schemaVersion);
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

    private static ImportedRun Parse(Stream stream, string hash, string? validationTarget, bool requireIdentity)
    {
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumTrxBytes,
            MaxCharactersFromEntities = 0,
            IgnoreComments = true
        });
        var definitions = new Dictionary<string, (string Name, string Feature, string[] Requirements, string[] Targets,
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
                if (requireIdentity && reader.GetAttribute("name") != "Mauve Governance test run")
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

            if (requireIdentity && inRunInfos && reader.Depth == 3 && reader.LocalName == "RunInfo" &&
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
                var metadata = ReadMetadata(subtree, requireIdentity);
                if (!definitions.TryAdd(id, (name, metadata.Feature, metadata.Requirements, metadata.Targets,
                    metadata.Identity, metadata.Assembly, metadata.Executor)))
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

            if (validationTarget is null && definition.Targets.Length != 0)
            {
                throw new InvalidDataException("Target-restricted TRX requires a validation target.");
            }
            return new TestObservation(
                result.Id, result.Name, definition.Feature, definition.Requirements, result.Outcome)
                {
                    ValidationTargets = validationTarget is null ? null : definition.Targets,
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

    private static (string Feature, string[] Requirements, string[] Targets, string? Identity,
        string? Assembly, string? Executor) ReadMetadata(
        XmlReader subtree, bool requireIdentity)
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

            if (requireIdentity && subtree.NodeType == XmlNodeType.Element &&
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
        if (features.Length != 1 || !IsFeature(features[0]))
        {
            throw new InvalidDataException("TRX test needs exactly one valid Feature property.");
        }

        var requirements = properties.Where(static item => item.Name == "Requirement")
            .Select(static item => item.Value)
            .ToArray();
        if (requirements.Any(item => item is null || !IsRequirement(item, features[0]!)) ||
            requirements.Distinct(StringComparer.Ordinal).Count() != requirements.Length)
        {
            throw new InvalidDataException("TRX test has invalid Requirement properties.");
        }

        var targets = properties.Where(static item => item.Name == "ValidationTarget")
            .Select(static item => item.Value).ToArray();
        if (targets.Any(static target => target is null || !ValidIdSuffix(target.AsSpan())) ||
            targets.Distinct(StringComparer.Ordinal).Count() != targets.Length)
        {
            throw new InvalidDataException("TRX test has invalid or duplicate validation target properties.");
        }
        if (requireIdentity && identity is null)
        {
            throw new InvalidDataException("TRX test definition has no runner identity.");
        }
        return (features[0]!, requirements.Select(static item => item!).Order(StringComparer.Ordinal).ToArray(),
            targets.Select(static item => item!).Order(StringComparer.Ordinal).ToArray(), identity, assembly, executor);
    }

    private static bool IsFeature(string? value) =>
        value is not null && value.StartsWith("FEAT-", StringComparison.Ordinal) &&
        ValidIdSuffix(value.AsSpan(5));

    private static bool IsRequirement(string value, string feature) =>
        value.StartsWith(feature + "-", StringComparison.Ordinal) &&
        ValidIdSuffix(value.AsSpan(feature.Length + 1));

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

    private static EvidenceReport Build(ImportedRun[] runs, int schemaVersion = 1)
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
            if (run.Sha256.Length != 64 || !run.Sha256.All(Uri.IsHexDigit) ||
                run.Sha256 != run.Sha256.ToUpperInvariant() ||
                string.IsNullOrWhiteSpace(run.RunId) || run.Tests.Length > MaximumResults ||
                run.Issues is { Length: > 64 } ||
                run.Issues?.Any(static issue => issue is null ||
                    issue.Kind is not ("assembly-cleanup" or "test-run-completion") ||
                    issue.Outcome is not ("Failed" or "Aborted" or "Canceled") ||
                    issue.Details is not { Length: > 0 and <= 4096 }) == true ||
                schemaVersion is 1 or 2 && run.Issues is not null)
            {
                throw new InvalidDataException("Governance report has an invalid run.");
            }
            if (schemaVersion == 1 && run.ValidationTarget is not null ||
                schemaVersion is 2 or 3 && (run.ValidationTarget is null ||
                    !ValidIdSuffix(run.ValidationTarget.AsSpan())))
            {
                throw new InvalidDataException("Governance report has an invalid run validation target.");
            }

            foreach (var test in run.Tests)
            {
                if (!IsFeature(test.Feature) ||
                    test.Requirements.Any(requirement => !IsRequirement(requirement, test.Feature)) ||
                    test.Requirements.Distinct(StringComparer.Ordinal).Count() != test.Requirements.Length ||
                    string.IsNullOrWhiteSpace(test.Id) || test.Id.Length > 4096 ||
                    string.IsNullOrWhiteSpace(test.Name) || test.Name.Length > 4096 ||
                    string.IsNullOrWhiteSpace(test.Outcome) || test.Outcome.Length > 4096 ||
                    schemaVersion == 1 && test.ValidationTargets is not null ||
                    schemaVersion is 2 or 3 && (test.ValidationTargets is null ||
                        test.ValidationTargets.Any(static target => target is null ||
                            !ValidIdSuffix(target.AsSpan())) ||
                        test.ValidationTargets.Distinct(StringComparer.Ordinal).Count() != test.ValidationTargets.Length ||
                        !test.ValidationTargets.SequenceEqual(test.ValidationTargets.Order(StringComparer.Ordinal))) ||
                    schemaVersion is 1 or 2 && test.RunnerFullyQualifiedName is not null ||
                    schemaVersion == 3 && (string.IsNullOrWhiteSpace(test.RunnerFullyQualifiedName) ||
                        test.RunnerFullyQualifiedName.Length > 4096) ||
                    schemaVersion is 1 or 2 && (test.RunnerAssemblyName is not null || test.RunnerExecutorUri is not null) ||
                    test.RunnerAssemblyName is not null && (string.IsNullOrWhiteSpace(test.RunnerAssemblyName) ||
                        test.RunnerAssemblyName.Length > 4096 || test.RunnerAssemblyName.Contains('/') ||
                        test.RunnerAssemblyName.Contains('\\')) ||
                    test.RunnerExecutorUri is not null && (string.IsNullOrWhiteSpace(test.RunnerExecutorUri) ||
                        test.RunnerExecutorUri.Length > 4096))
                {
                    throw new InvalidDataException("Governance report has an invalid test observation.");
                }

                var creditsCoverage = schemaVersion == 1 || test.ValidationTargets!.Length == 0 ||
                    test.ValidationTargets.Contains(run.ValidationTarget!, StringComparer.Ordinal);
                Add(features, (run.ValidationTarget, test.Feature), test.Outcome, creditsCoverage);
                foreach (var requirement in test.Requirements)
                {
                    Add(requirements, (run.ValidationTarget, requirement), test.Outcome, creditsCoverage);
                }

                Add(tests, (run.ValidationTarget, test.Feature + "/" + test.Id), test.Outcome, creditsCoverage);
            }

            foreach (var issue in run.Issues ?? [])
            {
                foreach (var feature in run.Tests.Select(static test => test.Feature)
                    .Distinct(StringComparer.Ordinal))
                {
                    AddIssue(features, (run.ValidationTarget, feature), issue.Outcome);
                }
                foreach (var requirement in run.Tests.SelectMany(static test => test.Requirements)
                    .Distinct(StringComparer.Ordinal))
                {
                    AddIssue(requirements, (run.ValidationTarget, requirement), issue.Outcome);
                }
            }
        }

        return new EvidenceReport(schemaVersion, sorted,
            Verdicts(features), Verdicts(requirements), Verdicts(tests));
    }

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
