using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mauve.Governance.Requirements;
using Mauve.Governance.TestResults;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.Tool;

internal sealed record ManualObservation(string Id, string Requirement, string ValidationTarget,
    string Procedure, string ProcedureVersion, string Operator, string Timestamp, string Artifact, string Outcome);
internal sealed record ManualEvidence(int SchemaVersion, ManualObservation[] Observations);
internal sealed record MatrixObservation(string Kind, string Id, string Outcome, string Provenance,
    bool CreditsCoverage)
{
    public ManualObservation? Manual { get; init; }
    public ProcedureObservation? Procedure { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RunIssue? Issue { get; init; }
}
internal sealed record MatrixCell(string Feature, string Requirement, string ValidationTarget, string Status,
    string ObservedStatus, ValidationGap[] Methods, MatrixObservation[] Observations)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TestCompleteness? TestCompleteness { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? MissingProcedures { get; init; }
}
internal sealed record MatrixFeature(string Feature, string ValidationTarget, string Status)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MatrixObservation[]? Issues { get; init; }
}
internal sealed record ValidationMatrixReport(int SchemaVersion, MatrixCell[] Cells, MatrixFeature[] Features)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string[]? ValidationTargets { get; init; }
}

internal static class ValidationMatrix
{
    private const int MaximumEvidenceBytes = 16 * 1024 * 1024;
    private const int MaximumObservations = 100_000;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 32,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    internal static string SummarizeStatusCounts(IEnumerable<MatrixCell> cells)
    {
        var counts = cells.GroupBy(static cell => cell.Status, StringComparer.Ordinal)
            .OrderBy(static group => group.Key, StringComparer.Ordinal)
            .Select(static group => $"{group.Key}={group.Count()}");
        var summary = string.Join(", ", counts);
        return summary.Length == 0 ? "none" : summary;
    }

    internal static string[] VerificationProblems(ValidationMatrixReport report, IReadOnlySet<string> targets)
    {
        static bool Accepted(string status) => status is "Passed" or "Waived";
        var problems = new List<string>();
        if (report.Cells.Length == 0) problems.Add("no applicable requirement cells");
        if (report.Features.Length == 0) problems.Add("no applicable feature targets");
        foreach (var target in targets.Order(StringComparer.Ordinal))
        {
            if (!report.Features.Any(feature => feature.ValidationTarget == target))
                problems.Add($"target {target} has no applicable features");
        }
        problems.AddRange(report.Cells.Where(cell => !Accepted(cell.Status))
            .OrderBy(cell => cell.Requirement, StringComparer.Ordinal)
            .ThenBy(cell => cell.ValidationTarget, StringComparer.Ordinal)
            .Select(cell => $"{cell.Requirement}/{cell.ValidationTarget}: {cell.Status}"));
        problems.AddRange(report.Features.Where(feature => !Accepted(feature.Status))
            .OrderBy(feature => feature.Feature, StringComparer.Ordinal)
            .ThenBy(feature => feature.ValidationTarget, StringComparer.Ordinal)
            .Select(feature => $"{feature.Feature}/{feature.ValidationTarget}: {feature.Status}"));
        return problems.ToArray();
    }

    internal static ValidationMatrixReport Build(TargetApplicability applicability, IReadOnlySet<string> targetIds,
        IReadOnlyList<ValidationGap> gaps, IEnumerable<EvidenceReport> automated,
        IEnumerable<string> manualPaths)
        => BuildCore(applicability, targetIds, gaps, automated, manualPaths, null, []);

    internal static ValidationMatrixReport Build(TargetApplicability applicability, IReadOnlySet<string> targetIds,
        IReadOnlyList<ValidationGap> gaps, IEnumerable<EvidenceReport> automated,
        IEnumerable<string> manualPaths, TraceabilityReport traceability,
        IEnumerable<string>? procedurePaths = null,
        IReadOnlyDictionary<string, RequirementDefinition>? requirementInventory = null,
        RequirementFeatureSummaries? featureSummaries = null)
        => BuildCore(applicability, targetIds, gaps, automated, manualPaths, traceability, procedurePaths ?? [],
            requirementInventory, featureSummaries);

    private static ValidationMatrixReport BuildCore(TargetApplicability applicability, IReadOnlySet<string> targetIds,
        IReadOnlyList<ValidationGap> gaps, IEnumerable<EvidenceReport> automated,
        IEnumerable<string> manualPaths, TraceabilityReport? traceability, IEnumerable<string> procedurePaths,
        IReadOnlyDictionary<string, RequirementDefinition>? requirementInventory = null,
        RequirementFeatureSummaries? featureSummaries = null)
    {
        var observations = new Dictionary<(string Requirement, string Target), List<MatrixObservation>>();
        var testObservations = new Dictionary<(string Requirement, string Target), List<MatchedTestObservation>>();
        var featureIssues = new Dictionary<(string Feature, string Target), List<MatrixObservation>>();
        if (traceability is not null)
        {
            if (!traceability.IsValid) throw new InvalidDataException("Source traceability contains diagnostics.");
            TestCompletenessEvaluator.ValidateIdentities(traceability);
        }
        var runs = new Dictionary<string, ImportedRun>(StringComparer.Ordinal);
        var runIds = new HashSet<string>(StringComparer.Ordinal);
        var observationCount = 0;
        var knownFeatures = featureSummaries is null
            ? null
            : featureSummaries.Active.Concat(featureSummaries.Planned)
                .Select(static feature => feature.FeatureId).ToHashSet(StringComparer.Ordinal);
        var activeFeatures = featureSummaries is null
            ? requirementInventory?.Values.Where(static definition => !definition.IsPlanned)
                .Select(static definition => definition.FeatureId).ToHashSet(StringComparer.Ordinal)
            : featureSummaries.Active.Select(static feature => feature.FeatureId).ToHashSet(StringComparer.Ordinal);
        foreach (var report in automated)
        {
            if (report.SchemaVersion != 3)
            {
                throw new InvalidDataException(
                    "A validation matrix requires schema-3 evidence; reimport " +
                    "runner-generated TRX with test details and governance metadata.");
            }
            foreach (var run in report.Runs)
            {
                if (run.ValidationTarget is null || !targetIds.Contains(run.ValidationTarget))
                {
                    throw new InvalidDataException("Automated evidence has an unknown validation target.");
                }
                if (run.Tests.Length == 0 && run.Issues is { Length: > 0 })
                {
                    var issueKinds = string.Join(", ", run.Issues.Select(static issue => issue.Kind)
                        .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
                    throw new InvalidDataException(
                        $"Automated run '{run.RunId}' ({run.Sha256}) has run issues [{issueKinds}] but no test observations; the matrix cannot attribute the issue to a feature or requirement.");
                }
                if (runs.TryGetValue(run.Sha256, out var previous))
                {
                    if (JsonSerializer.Serialize(previous, Options) != JsonSerializer.Serialize(run, Options))
                    {
                        throw new InvalidDataException("Automated reports contain conflicting copies of a run.");
                    }
                    continue;
                }
                if (!runIds.Add(run.RunId))
                {
                    throw new InvalidDataException("Automated reports contain conflicting run identities.");
                }
                if (runs.Count >= 1_000)
                {
                    throw new InvalidDataException("Evidence matrix exceeds the automated run limit.");
                }
                runs.Add(run.Sha256, run);
                foreach (var test in run.Tests)
                {
                    var testFeatures = EvidenceFeatures(test);
                    if (test.ValidationTargets is null ||
                        test.ValidationTargets.Any(target => !targetIds.Contains(target)))
                    {
                        throw new InvalidDataException("Automated evidence contains an unknown feature or test target.");
                    }
                    if (knownFeatures is not null && testFeatures.Any(feature => !knownFeatures.Contains(feature)))
                    {
                        throw new InvalidDataException("Automated evidence contains an unknown feature or test target.");
                    }
                    if (activeFeatures is null && testFeatures.Any(feature =>
                            !applicability.Features.TryGetValue(feature, out var targets) ||
                            test.ValidationTargets.Any(target => !targets.Contains(target))))
                    {
                        throw new InvalidDataException("Automated evidence contains an unknown feature or test target.");
                    }
                    if (activeFeatures is not null && testFeatures.Any(feature =>
                            activeFeatures.Contains(feature) &&
                            (!applicability.Features.TryGetValue(feature, out var targets) ||
                                 test.ValidationTargets.Any(target => !targets.Contains(target)))))
                    {
                        throw new InvalidDataException("Automated evidence contains an unknown feature or test target.");
                    }

                    foreach (var link in EvidenceLinks(test))
                    {
                        RequirementDefinition? definition = null;
                        if (requirementInventory is not null &&
                            !requirementInventory.TryGetValue(link.Requirement, out definition))
                        {
                            throw new InvalidDataException(
                                $"Automated evidence refers to unknown requirement '{link.Requirement}' in test '{test.Name}'.");
                        }
                        if (definition is not null && definition.FeatureId != link.Feature)
                        {
                            throw new InvalidDataException(
                                $"Automated evidence links '{link.Requirement}' to '{link.Feature}', " +
                                $"but its documented owner is '{definition.FeatureId}'.");
                        }
                        if (definition is not null && definition.IsPlanned)
                        {
                            continue;
                        }
                        if (!applicability.Requirements.TryGetValue(link.Requirement, out var applicable) ||
                            applicability.RequirementFeatures[link.Requirement] != link.Feature)
                        {
                            throw new InvalidDataException("Automated evidence refers to an unknown or inapplicable requirement.");
                        }
                        if (!applicable.Contains(run.ValidationTarget)) continue;
                        Add(observations, (link.Requirement, run.ValidationTarget),
                            new("automated", test.Id, test.Outcome, run.RunId + "/" + run.Sha256,
                                test.ValidationTargets.Length == 0 ||
                                test.ValidationTargets.Contains(run.ValidationTarget, StringComparer.Ordinal)),
                            ref observationCount);
                        if (traceability is not null)
                        {
                            var key = (link.Requirement, run.ValidationTarget);
                            if (!testObservations.TryGetValue(key, out var list))
                            {
                                list = [];
                                testObservations.Add(key, list);
                            }
                            list.Add(new(test, run.RunId));
                        }
                    }
                }
                foreach (var issue in run.Issues ?? [])
                {
                    var provenance = run.RunId + "/" + run.Sha256;
                    foreach (var feature in run.Tests.SelectMany(EvidenceFeatures)
                        .Distinct(StringComparer.Ordinal))
                    {
                        if (activeFeatures is not null && !activeFeatures.Contains(feature))
                        {
                            continue;
                        }
                        if (!applicability.Features[feature].Contains(run.ValidationTarget))
                        {
                            continue;
                        }

                        Add(featureIssues, (feature, run.ValidationTarget),
                            new("run-issue", issue.Kind, issue.Outcome, provenance, false)
                            {
                                Issue = issue
                            }, ref observationCount);
                    }
                    foreach (var requirement in run.Tests.SelectMany(EvidenceLinks)
                        .Where(link => requirementInventory is null ||
                            requirementInventory.TryGetValue(link.Requirement, out var definition) &&
                            !definition.IsPlanned && definition.FeatureId == link.Feature)
                        .Select(static link => link.Requirement)
                        .Distinct(StringComparer.Ordinal))
                    {
                        if (!applicability.Requirements.TryGetValue(requirement, out var targets) ||
                            !targets.Contains(run.ValidationTarget))
                        {
                            continue;
                        }

                        Add(observations, (requirement, run.ValidationTarget),
                            new("run-issue", issue.Kind, issue.Outcome, provenance, false)
                            {
                                Issue = issue
                            }, ref observationCount);
                    }
                }
            }
        }

        var manual = new Dictionary<string, ManualObservation>(StringComparer.Ordinal);
        foreach (var path in manualPaths)
        {
            foreach (var item in ReadManual(path))
            {
                if (manual.TryGetValue(item.Id, out var previous))
                {
                    if (previous != item)
                    {
                        throw new InvalidDataException("Manual evidence contains a conflicting observation identity.");
                    }
                    continue;
                }
                if (!applicability.Requirements.TryGetValue(item.Requirement, out var targets) ||
                    !targets.Contains(item.ValidationTarget) ||
                    !gaps.Any(gap => gap.RequirementId == item.Requirement &&
                        gap.Method == ValidationMethod.Manual &&
                        gap.ValidationTargets.Contains(item.ValidationTarget, StringComparer.Ordinal) &&
                        Procedure(gap.EvidenceOrProcedure) == item.Procedure))
                {
                    throw new InvalidDataException("Manual observation does not match an applicable declared procedure.");
                }
                manual.Add(item.Id, item);
                Add(observations, (item.Requirement, item.ValidationTarget),
                    new("manual", item.Id, item.Outcome, item.Id, true) { Manual = item },
                    ref observationCount);
            }
        }

        var procedures = new Dictionary<string, ProcedureObservation>(StringComparer.Ordinal);
        foreach (var path in procedurePaths)
        {
            foreach (var item in AutomatedProcedures.Read(path, Options))
            {
                if (procedures.TryGetValue(item.Id, out var previous))
                {
                    if (previous != item)
                        throw new InvalidDataException("Procedure evidence contains a conflicting observation identity.");
                    continue;
                }
                if (!applicability.Requirements.TryGetValue(item.Requirement, out var targets) ||
                    !targets.Contains(item.ValidationTarget) ||
                    !gaps.Any(gap => gap.RequirementId == item.Requirement &&
                        gap.Method is ValidationMethod.PortableAutomated or ValidationMethod.EnvironmentGatedAutomated &&
                        gap.ValidationTargets.Contains(item.ValidationTarget, StringComparer.Ordinal) &&
                        AutomatedProcedures.Paths(gap).Contains(item.Procedure, StringComparer.Ordinal)))
                    throw new InvalidDataException("Procedure observation does not match an applicable automated procedure.");
                procedures.Add(item.Id, item);
                Add(observations, (item.Requirement, item.ValidationTarget),
                    new("procedure", item.Id, item.Outcome, item.Id, true) { Procedure = item }, ref observationCount);
            }
        }

        var cells = applicability.Requirements.OrderBy(static pair => pair.Key, StringComparer.Ordinal)
            .SelectMany(pair => pair.Value.Order(StringComparer.Ordinal).Select(target =>
            {
                var methods = gaps.Where(gap => gap.RequirementId == pair.Key &&
                    gap.ValidationTargets.Contains(target, StringComparer.Ordinal)).ToArray();
                var evidence = observations.GetValueOrDefault((pair.Key, target)) ?? [];
                var completeness = traceability is null ? null : TestCompletenessEvaluator.Evaluate(
                    traceability.Tests, pair.Key, target,
                    testObservations.GetValueOrDefault((pair.Key, target)) ?? []);
                var status = Status(methods, evidence, completeness);
                return new MatrixCell(applicability.RequirementFeatures[pair.Key], pair.Key, target,
                    status, ObservedStatus(evidence), methods, evidence.OrderBy(item => item.Kind, StringComparer.Ordinal)
                        .ThenBy(item => item.Provenance, StringComparer.Ordinal)
                        .ThenBy(item => item.Id, StringComparer.Ordinal).ToArray())
                    {
                        TestCompleteness = completeness,
                        MissingProcedures = completeness is null ? null : MissingProcedures(methods, evidence)
                    };
            })).ToArray();
        var featureCells = cells.GroupBy(cell => (cell.Feature, cell.ValidationTarget))
            .ToDictionary(group => group.Key, group => group.Select(cell => cell.Status).ToArray());
        var features = applicability.Features.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .SelectMany(pair => pair.Value.Order(StringComparer.Ordinal).Select(target =>
            {
                var issues = featureIssues.GetValueOrDefault((pair.Key, target)) ?? [];
                var statuses = featureCells.TryGetValue((pair.Key, target), out var cellStatuses)
                    ? cellStatuses.ToList()
                    : [];
                if (issues.Count > 0)
                {
                    statuses.Add(ObservedStatus(issues));
                }

                return new MatrixFeature(pair.Key, target,
                    statuses.Count > 0 ? Aggregate(statuses) : "NotObserved")
                {
                    Issues = issues.Count == 0 ? null : issues.OrderBy(issue => issue.Provenance, StringComparer.Ordinal)
                        .ThenBy(issue => issue.Id, StringComparer.Ordinal).ToArray()
                };
            })).ToArray();
        return new(traceability is null ? 1 : 2, cells, features)
            { ValidationTargets = traceability is null ? null : targetIds.Order(StringComparer.Ordinal).ToArray() };
    }

    private static string[] EvidenceFeatures(TestObservation test) =>
        test.Features ?? [test.Feature];

    private static EvidenceRequirementLink[] EvidenceLinks(TestObservation test) =>
        test.RequirementLinks ?? test.Requirements.Select(requirement =>
            new EvidenceRequirementLink(test.Feature, requirement)).ToArray();

    internal static void Save(ValidationMatrixReport report, string path)
    {
        var destination = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $".governance-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                JsonSerializer.Serialize(stream, report, Options);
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

    private static ManualObservation[] ReadManual(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumEvidenceBytes)
        {
            throw new InvalidDataException("Manual evidence exceeds the size limit.");
        }
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 32 });
        RejectDuplicates(document.RootElement);
        var input = document.RootElement.Deserialize<ManualEvidence>(Options)
            ?? throw new InvalidDataException("Manual evidence is empty.");
        if (input.SchemaVersion != 1 || input.Observations is null ||
            input.Observations.Length > MaximumObservations)
        {
            throw new InvalidDataException("Manual evidence schema is invalid.");
        }
        foreach (var item in input.Observations)
        {
            if (item is null || new[] { item.Id, item.Requirement, item.ValidationTarget, item.Procedure,
                    item.ProcedureVersion, item.Operator, item.Timestamp, item.Artifact }
                    .Any(value => string.IsNullOrWhiteSpace(value) || value.Length > 4096) ||
                !ValidationTargets.IsValidId(item.ValidationTarget) ||
                item.Outcome is not ("Passed" or "Failed" or "Skipped" or "NotExecuted" or "Unavailable" or "Other") ||
                !DateTimeOffset.TryParse(item.Timestamp, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out _) ||
                !(item.Timestamp.EndsWith('Z') ||
                  System.Text.RegularExpressions.Regex.IsMatch(item.Timestamp, @"[+-]\d\d:\d\d$")))
            {
                throw new InvalidDataException("Manual observation has invalid or incomplete provenance.");
            }
        }
        return input.Observations;
    }

    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                {
                    throw new InvalidDataException("Manual evidence contains duplicate JSON fields.");
                }
                RejectDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray()) RejectDuplicates(item);
        }
    }

    internal static string Procedure(string value)
    {
        value = value.Trim();
        if (value.StartsWith('`') && value.EndsWith('`') && value.Length > 2) return value[1..^1];
        var match = System.Text.RegularExpressions.Regex.Match(value, @"^\[[^\]]+\]\(([^()\s]+)\)$");
        return match.Success ? match.Groups[1].Value : value;
    }

    private static void Add(Dictionary<(string Requirement, string Target), List<MatrixObservation>> observations,
        (string Requirement, string Target) key, MatrixObservation value, ref int observationCount)
    {
        if (!observations.TryGetValue(key, out var list))
        {
            list = [];
            observations.Add(key, list);
        }
        if (observationCount >= MaximumObservations)
        {
            throw new InvalidDataException("Evidence matrix exceeds the observation limit.");
        }
        list.Add(value);
        observationCount++;
    }

    private static string Status(ValidationGap[] methods, List<MatrixObservation> observations,
        TestCompleteness? completeness)
    {
        var observed = ObservedStatus(observations);
        if (observed is "Mixed" or "Failed" or "Indeterminate" or "Unavailable") return observed;
        if (methods.Any(item => item.Method == ValidationMethod.Waived)) return "Waived";
        if (methods.Length == 0 || methods.Any(item => item.Method == ValidationMethod.Missing)) return "Missing";
        if (methods.Any(item => item.Method == ValidationMethod.Manual &&
            !observations.Any(observation => observation.Manual?.Procedure == Procedure(item.EvidenceOrProcedure) &&
                observation.Outcome is "Passed" or "Failed" or "Other"))) return "ManualPending";
        if (completeness is not null && completeness.Completeness == "Partial") return "Incomplete";
        if (completeness is not null && completeness.Completeness == "None")
            return observations.Any(item => item.Kind is "manual" or "procedure" &&
                    item.Outcome == "Passed" && item.CreditsCoverage)
                ? "Incomplete" : "NotObserved";
        if (methods.Any(item => item.Method is ValidationMethod.PortableAutomated or ValidationMethod.EnvironmentGatedAutomated))
        {
            if (completeness is not null)
            {
                var procedurePaths = methods
                    .Where(item => item.Method is ValidationMethod.PortableAutomated or ValidationMethod.EnvironmentGatedAutomated)
                    .SelectMany(AutomatedProcedures.Paths).Distinct(StringComparer.Ordinal).ToArray();
                var missingProcedures = MissingProcedures(methods, observations);
                if (missingProcedures.Length > 0)
                    return completeness.Completeness is "Complete" or "Partial" ||
                        observations.Any(item => item.Kind == "procedure" && item.Outcome == "Passed")
                        ? "Incomplete" : "NotObserved";
                if (completeness.Completeness == "NotApplicable" && procedurePaths.Length == 0) return "NotObserved";
                return observed == "Passed" ? "Passed" : observed;
            }
            if (!observations.Any(item => item.Kind == "automated" && item.CreditsCoverage &&
                    item.Outcome is not ("Skipped" or "NotExecuted"))) return "NotObserved";
            // Ledger references are free text and cannot be reliably matched to TRX test identities.
            return "Indeterminate";
        }
        return observed;
    }

    private static string[] MissingProcedures(ValidationGap[] methods, List<MatrixObservation> observations) =>
        methods.Where(item => item.Method is ValidationMethod.PortableAutomated or ValidationMethod.EnvironmentGatedAutomated)
            .SelectMany(AutomatedProcedures.Paths).Distinct(StringComparer.Ordinal)
            .Where(path => !observations.Any(item => item.Procedure?.Procedure == path &&
                item.Outcome is "Passed" or "Failed" or "Other"))
            .Order(StringComparer.Ordinal).ToArray();

    private static string ObservedStatus(List<MatrixObservation> observations)
    {
        var passed = observations.Any(item => item.Outcome == "Passed" && item.CreditsCoverage);
        var failed = observations.Any(item => item.Outcome == "Failed");
        if (passed && failed) return "Mixed";
        if (failed) return "Failed";
        if (observations.Any(item => item.Outcome is not ("Passed" or "Failed" or "Skipped" or "NotExecuted" or "Unavailable")))
            return "Indeterminate";
        if (observations.Any(item => item.Outcome == "Unavailable")) return "Unavailable";
        return passed ? "Passed" : "NotObserved";
    }

    private static string Aggregate(IEnumerable<string> statuses)
    {
        var values = statuses.ToHashSet(StringComparer.Ordinal);
        if (values.Contains("Mixed") || values.Contains("Failed") && values.Contains("Passed")) return "Mixed";
        foreach (var status in new[] { "Failed", "Indeterminate", "Unavailable", "Missing", "ManualPending", "Incomplete", "NotObserved", "Waived", "Passed" })
        {
            if (values.Contains(status)) return status;
        }
        return "NotObserved";
    }
}
