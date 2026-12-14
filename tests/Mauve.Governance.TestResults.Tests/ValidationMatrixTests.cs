using Mauve.Governance.Requirements;
using Mauve.Governance.TestResults;
using Mauve.Governance.Tool;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.TestResults.Tests;

public sealed class ValidationMatrixTests
{
    [Theory]
    [InlineData("Passed", true)]
    [InlineData("Waived", true)]
    [InlineData("Failed", false)]
    [InlineData("Mixed", false)]
    [InlineData("Indeterminate", false)]
    [InlineData("Unavailable", false)]
    [InlineData("Missing", false)]
    [InlineData("ManualPending", false)]
    [InlineData("Incomplete", false)]
    [InlineData("NotObserved", false)]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Verification_accepts_only_passed_or_waived_statuses(string status, bool accepted)
    {
        var cell = new MatrixCell("FEAT-1", "FEAT-1-001", "portable", status, status, [], []);
        var report = new ValidationMatrixReport(2, [cell], [new("FEAT-1", "portable", status)]);
        Assert.Equal(accepted, ValidationMatrix.VerificationProblems(report,
            new HashSet<string>(["portable"], StringComparer.Ordinal)).Length == 0);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Verification_rejects_empty_or_unrepresented_targets()
    {
        var targets = new HashSet<string>(["portable", "azure"], StringComparer.Ordinal);
        Assert.NotEmpty(ValidationMatrix.VerificationProblems(new(2, [], []), targets));
        var report = new ValidationMatrixReport(2,
            [new("FEAT-1", "FEAT-1-001", "portable", "Passed", "Passed", [], [])],
            [new("FEAT-1", "portable", "Passed")]);
        Assert.Contains("target azure has no applicable features",
            ValidationMatrix.VerificationProblems(report, targets));
    }

    [Theory]
    [InlineData("Failed", "Failed")]
    [InlineData("Other", "Indeterminate")]
    [InlineData("Unavailable", "Unavailable")]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Waiver_does_not_override_observed_negative_outcomes(string outcome, string expected)
    {
        using var fixture = new Fixture();
        var waiver = new ValidationGap("FEAT-1-001", ValidationMethod.Waived, "", "Team", "", "")
            { ValidationTargets = ["portable"] };
        var report = fixture.Automated("negative", outcome, "portable");
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets,
            [.. fixture.Gaps, waiver], [report], []);
        Assert.Equal(expected, Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "portable").Status);
        Assert.NotEmpty(ValidationMatrix.VerificationProblems(matrix, fixture.Targets));
    }

    [Theory]
    [InlineData("ManualPending")]
    [InlineData("Incomplete")]
    [InlineData("NotObserved")]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Waived_missing_cell_does_not_hide_an_unresolved_feature(string expected)
    {
        using var fixture = new Fixture();
        var targets = new HashSet<string>(["portable"], StringComparer.Ordinal);
        var applicability = new TargetApplicability(
            new Dictionary<string, IReadOnlySet<string>> { ["FEAT-1"] = targets },
            new Dictionary<string, IReadOnlySet<string>> {
                ["FEAT-1-001"] = targets, ["FEAT-1-002"] = targets
            })
        {
            RequirementFeatures = new Dictionary<string, string> {
                ["FEAT-1-001"] = "FEAT-1", ["FEAT-1-002"] = "FEAT-1"
            }
        };
        var gaps = new[] {
            new ValidationGap("FEAT-1-001", ValidationMethod.Missing, "", "Team", "", "Missing") { ValidationTargets = ["portable"] },
            new ValidationGap("FEAT-1-001", ValidationMethod.Waived, "", "Team", "", "") { ValidationTargets = ["portable"] },
            new ValidationGap("FEAT-1-002", expected == "ManualPending" ? ValidationMethod.Manual : ValidationMethod.PortableAutomated,
                expected == "ManualPending" ? "`procedures/check.md`" : "Test", "Team", "", "") { ValidationTargets = ["portable"] }
        };
        var source = Source("xUnit v2/v3", [
            new("App.Tests.Works(int)#0001", "Inline", "", ["1"]),
            new("App.Tests.Works(int)#0002", "Inline", "", ["2"])
        ]);
        source = source with { Tests = [source.Tests[0] with { Requirements = ["FEAT-1-001", "FEAT-1-002"] }] };
        var reports = expected == "Incomplete"
            ? new[] { fixture.Identified("run", "Passed", "portable", "App.Tests.Works",
                "App.Tests.Works(value: 1)", "FEAT-1-002") }
            : [];
        var matrix = ValidationMatrix.Build(applicability, targets, gaps, reports, [], source);
        Assert.Equal("Waived", Assert.Single(matrix.Cells, cell => cell.Requirement == "FEAT-1-001").Status);
        Assert.Equal(expected, Assert.Single(matrix.Cells, cell => cell.Requirement == "FEAT-1-002").Status);
        Assert.Equal(expected, Assert.Single(matrix.Features).Status);
        Assert.NotEmpty(ValidationMatrix.VerificationProblems(matrix, targets));
    }

    [Theory]
    [InlineData("MSTest", "Works (1)", "App.Tests.Works")]
    [InlineData("NUnit", "Works(1)", "App.Tests.Works(1)")]
    [InlineData("xUnit v2/v3", "App.Tests.Works(value: 1)", "App.Tests.Works")]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Static_cases_require_each_distinct_expected_case(string framework, string display, string identity)
    {
        using var fixture = new Fixture();
        var source = Source(framework, [
            new("App.Tests.Works(int)#0001", "Inline", "", ["1"]),
            new("App.Tests.Works(int)#0002", "Inline", "", ["2"])
        ]);
        var first = fixture.Identified("first", "Passed", "portable", identity, display);
        var duplicate = fixture.Identified("duplicate", "Passed", "portable", identity, display);
        var partial = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps,
            [first, duplicate], [], source);
        var cell = Assert.Single(partial.Cells, item => item.ValidationTarget == "portable");
        Assert.Equal("Incomplete", cell.Status);
        Assert.Equal("Partial", cell.TestCompleteness?.Completeness);
        Assert.Single(cell.TestCompleteness!.MissingTests);
        Assert.Equal("Incomplete", Assert.Single(partial.Features, item => item.ValidationTarget == "portable").Status);

        var nextDisplay = display.Replace("1", "2", StringComparison.Ordinal);
        var nextIdentity = identity.Replace("(1)", "(2)", StringComparison.Ordinal);
        var second = fixture.Identified("second", "Passed", "portable", nextIdentity, nextDisplay);
        var complete = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps,
            [first, second], [], source);
        Assert.Equal("Passed", Assert.Single(complete.Cells, item => item.ValidationTarget == "portable").Status);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Indistinguishable_inline_cases_cannot_share_observation_credit()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [
            new("App.Tests.Works(int)#0001", "Inline", "", ["1"]),
            new("App.Tests.Works(int)#0002", "Inline", "", ["1"])
        ]);
        var first = fixture.Identified("first", "Passed", "portable",
            "App.Tests.Works", "App.Tests.Works(value: 1)");
        var repeated = fixture.Identified("repeated", "Passed", "portable",
            "App.Tests.Works", "App.Tests.Works(value: 1)");
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps,
            [first, repeated], [], source);
        var cell = Assert.Single(matrix.Cells, item => item.ValidationTarget == "portable");
        Assert.NotEqual("Passed", cell.Status);
        Assert.Equal(2, cell.TestCompleteness!.MissingTests.Length);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Dynamic_observation_is_non_exhaustive_and_unknown_observations_do_not_credit_tests()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [new("App.Tests.Works(int)#0001", "DynamicSource", "", [])]);
        var wrong = fixture.Identified("wrong", "Passed", "portable", "App.Tests.Other", "App.Tests.Other");
        var skipped = fixture.Identified("skip", "Skipped", "portable", "App.Tests.Works", "App.Tests.Works(value: 1)");
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps,
            [wrong, skipped], [], source);
        var cell = Assert.Single(matrix.Cells, item => item.ValidationTarget == "portable");
        Assert.Equal("NotObserved", cell.Status);
        Assert.Single(cell.TestCompleteness!.DynamicTests);
        Assert.Single(cell.TestCompleteness.UnmatchedObservations);
        var run = fixture.Identified("run", "Passed", "portable", "App.Tests.Works", "App.Tests.Works(value: 1)");
        matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [run], [], source);
        cell = Assert.Single(matrix.Cells, item => item.ValidationTarget == "portable");
        Assert.Equal("Passed", cell.Status);
        Assert.Single(cell.TestCompleteness!.DynamicTests);
        var portableOnly = matrix with {
            Cells = matrix.Cells.Where(item => item.ValidationTarget == "portable").ToArray(),
            Features = matrix.Features.Where(item => item.ValidationTarget == "portable").ToArray()
        };
        Assert.Empty(ValidationMatrix.VerificationProblems(portableOnly,
            new HashSet<string>(["portable"], StringComparer.Ordinal)));
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Dynamic_observations_cannot_prove_an_identically_rendered_inline_case()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [
            new("App.Tests.Works(int)#0001", "Inline", "", ["1"]),
            new("App.Tests.Works(int)#0002", "DynamicSource", "", [])
        ]);
        var run = fixture.Identified("run", "Passed", "portable", "App.Tests.Works", "App.Tests.Works(value: 1)");
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [run], [], source);
        var cell = Assert.Single(matrix.Cells, item => item.ValidationTarget == "portable");
        Assert.Equal("Incomplete", cell.Status);
        Assert.Equal(["App.Tests.Works(int)#0001"], cell.TestCompleteness!.MissingTests);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Xunit_string_cases_require_exact_untruncated_escaped_values()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [
            new("App.Tests.Works(int)#0001", "Inline", "", ["\"line\\nnext\""]),
            new("App.Tests.Works(int)#0002", "Inline", "", ["\"" + new string('x', 60) + "\""])
        ]);
        var run = fixture.Identified("run", "Passed", "portable", "App.Tests.Works", "App.Tests.Works(value: \"line\\nnext\")");
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [run], [], source);
        var cell = Assert.Single(matrix.Cells, item => item.ValidationTarget == "portable");
        Assert.Equal("Incomplete", cell.Status);
        Assert.Equal(["App.Tests.Works(int)#0002"], cell.TestCompleteness!.MissingTests);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Xunit_v2_long_string_case_requires_exact_runner_identity()
    {
        using var fixture = new Fixture();
        const string method = "Mauve.Governance.Requirements.Tests.ValidationTargetsTests.Rejects_invalid_feature_applicability";
        const string testId = "b56d2016-de0b-bd9a-4aea-3652e357cf40";
        var source = Source("xUnit v2/v3", [
            new(method + "(string)#0001", "Inline", "",
                ["\"**Validation targets:** `portable`\\n**Validation targets:** `azure`\""])
        ]);
        source = source with { Tests = [source.Tests[0] with { Id = method + "(string)" }] };
        var path = fixture.Write("actual-id.trx", $$"""
            <TestRun id="actual-id" name="Mauve Governance test run"><TestDefinitions>
            <UnitTest id="{{testId}}" name="truncated"><Properties><Property Name="Feature" Value="FEAT-1"/>
            <Property Name="Requirement" Value="FEAT-1-001"/></Properties>
            <TestMethod className="{{method}}" codeBase="/test/Mauve.Governance.Requirements.Tests.dll"
              adapterTypeName="executor://xunit/VsTestRunner3/netcore/"/></UnitTest>
            </TestDefinitions><Results><UnitTestResult testId="{{testId}}" testName="truncated"
              outcome="Passed"/></Results></TestRun>
            """);
        var report = TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, path, "portable");
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [report], [], source);
        Assert.Equal("Passed", Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "portable").Status);

        var changedCase = source.Tests[0].Cases[0] with {
            Arguments = ["\"**Validation targets:** `portable`\\n**Validation targets:** `other`\""]
        };
        var changedSource = source with { Tests = [source.Tests[0] with { Cases = [changedCase] }] };
        matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [report], [], changedSource);
        Assert.Equal("NotObserved", Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "portable").Status);

        foreach (var (name, changed) in new[] {
            ("assembly", File.ReadAllText(path).Replace("Requirements.Tests.dll", "Other.Tests.dll", StringComparison.Ordinal)),
            ("executor", File.ReadAllText(path).Replace("VsTestRunner3", "UnknownRunner", StringComparison.Ordinal)),
            ("case", File.ReadAllText(path).Replace(testId, "9c20f15b-963d-5d59-5e07-987258f21113", StringComparison.Ordinal))
        })
        {
            var other = fixture.Write(name + ".trx", changed);
            var otherReport = TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, other, "portable");
            matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [otherReport], [], source);
            Assert.Equal("NotObserved", Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "portable").Status);
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Rejects_ambiguous_source_methods_and_legacy_evidence()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [new("App.Tests.Works(int)#0001", "Method", "", [])]);
        var overload = source.Tests[0] with { Id = "App.Tests.Works(string)" };
        var ambiguous = source with { Tests = [source.Tests[0], overload] };
        Assert.Throws<InvalidDataException>(() =>
            ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [], [], ambiguous));
        Assert.Throws<InvalidDataException>(() =>
            ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps,
                [new EvidenceReport(2, [], [], [], [])], [], source));
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-003")]
    public void Run_issues_change_matrix_verdict_without_becoming_test_observations()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3",
            [new("App.Tests.Works(int)#0001", "Inline", "", ["1"])]);
        var clean = fixture.Identified("clean", "Passed", "portable",
            "App.Tests.Works", "App.Tests.Works(value: 1)");
        var withIssue = fixture.IdentifiedWithIssue("cleanup", "Passed", "portable",
            "App.Tests.Works", "App.Tests.Works(value: 1)",
            new("assembly-cleanup", "Failed", "Assembly cleanup failed: fixture details."));

        var cleanMatrix = ValidationMatrix.Build(
            fixture.Applicability, fixture.Targets, fixture.Gaps, [clean], [], source);
        var issueMatrix = ValidationMatrix.Build(
            fixture.Applicability, fixture.Targets, fixture.Gaps, [withIssue], [], source);
        var cleanCell = Assert.Single(cleanMatrix.Cells,
            cell => cell.ValidationTarget == "portable");
        var issueCell = Assert.Single(issueMatrix.Cells,
            cell => cell.ValidationTarget == "portable");

        Assert.Equal("Passed", cleanCell.Status);
        Assert.Equal("Mixed", issueCell.Status);
        var feature = Assert.Single(issueMatrix.Features,
            item => item.ValidationTarget == "portable");
        Assert.Equal("Mixed", feature.Status);
        Assert.Equal("Assembly cleanup failed: fixture details.",
            Assert.Single(feature.Issues!).Issue!.Details);
        Assert.Equal(cleanCell.TestCompleteness!.Completeness, issueCell.TestCompleteness!.Completeness);
        Assert.Equal(cleanCell.TestCompleteness.ExpectedTests, issueCell.TestCompleteness.ExpectedTests);
        Assert.Equal(cleanCell.TestCompleteness.ObservedTests, issueCell.TestCompleteness.ObservedTests);
        Assert.Equal(cleanCell.TestCompleteness.MissingTests, issueCell.TestCompleteness.MissingTests);
        Assert.Single(issueCell.Observations, observation => observation.Kind == "automated");
        var observation = Assert.Single(issueCell.Observations,
            item => item.Kind == "run-issue");
        Assert.Equal("assembly-cleanup", observation.Id);
        Assert.Equal("Failed", observation.Outcome);
        Assert.StartsWith("cleanup/", observation.Provenance, StringComparison.Ordinal);
        Assert.Equal("Assembly cleanup failed: fixture details.", observation.Issue!.Details);
        var path = fixture.Write("matrix.json", "");
        ValidationMatrix.Save(issueMatrix, path);
        Assert.Contains("Assembly cleanup failed: fixture details.", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Contains(observation.Provenance, File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Planned_requirement_links_are_retained_but_do_not_create_matrix_coverage()
    {
        using var fixture = new Fixture();
        var sourceTest = new TraceabilityTest("App.Tests.Works()", "xUnit v2/v3", "test.cs", 1,
            "FEAT-1", ["FEAT-1-001", "FEAT-5-001"],
            [new("App.Tests.Works()#0001", "Method", "", [])])
        {
            Features = ["FEAT-1", "FEAT-5"],
            RequirementLinks =
            [
                new("FEAT-1", "FEAT-1-001"),
                new("FEAT-5", "FEAT-5-001")
            ]
        };
        var source = new TraceabilityReport(2, "source only", [sourceTest], [], []);
        var observation = new TestObservation("test", "App.Tests.Works()", "FEAT-1",
            ["FEAT-1-001", "FEAT-5-001"], "Passed")
        {
            Features = ["FEAT-1", "FEAT-5"],
            RequirementLinks =
            [
                new("FEAT-1", "FEAT-1-001"),
                new("FEAT-5", "FEAT-5-001")
            ],
            ValidationTargets = [],
            RunnerFullyQualifiedName = "App.Tests.Works"
        };
        var run = new ImportedRun(new string('A', 64), "run", [observation])
            { ValidationTarget = "portable" };
        var report = new EvidenceReport(3, [run], [], [], []);
        var inventory = new Dictionary<string, RequirementDefinition>(StringComparer.Ordinal)
        {
            ["FEAT-1-001"] = new("FEAT-1-001", "FEAT-1", false),
            ["FEAT-5-001"] = new("FEAT-5-001", "FEAT-5", true)
        };

        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets,
            fixture.Gaps, [report], [], source, requirementInventory: inventory);

        var cell = Assert.Single(matrix.Cells, item => item.ValidationTarget == "portable");
        Assert.Equal("FEAT-1-001", cell.Requirement);
        Assert.Equal("Passed", cell.Status);
        Assert.DoesNotContain(matrix.Cells, item => item.Requirement == "FEAT-5-001");
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Feature_inventory_accepts_planned_feature_only_links_and_rejects_unknown_features()
    {
        using var fixture = new Fixture();
        var features = new RequirementFeatureSummaries(
            [new("FEAT-1", 1)],
            [new("FEAT-5", 0)]);
        var requirements = new Dictionary<string, RequirementDefinition>(StringComparer.Ordinal)
        {
            ["FEAT-1-001"] = new("FEAT-1-001", "FEAT-1", false)
        };
        var sourceTest = new TraceabilityTest("App.Tests.Works()", "xUnit v2/v3", "test.cs", 1,
            "FEAT-5", [], [])
        {
            Features = ["FEAT-5"],
            RequirementLinks = []
        };
        var plannedSource = new TraceabilityReport(2, "source only", [sourceTest], [], []);
        RepositoryValidator.ValidateTestLinks(plannedSource, requirements, features);

        var unknownSource = plannedSource with
        {
            Tests = [sourceTest with { Feature = "FEAT-99", Features = ["FEAT-99"] }]
        };
        Assert.Throws<InvalidDataException>(() =>
            RepositoryValidator.ValidateTestLinks(unknownSource, requirements, features));

        var observation = new TestObservation("test", "App.Tests.Works()", "FEAT-5", [], "Passed")
        {
            Features = ["FEAT-5"],
            RequirementLinks = [],
            ValidationTargets = [],
            RunnerFullyQualifiedName = "App.Tests.Works"
        };
        var report = new EvidenceReport(3,
            [new ImportedRun(new string('A', 64), "run", [observation]) { ValidationTarget = "portable" }],
            [], [], []);
        var source = new TraceabilityReport(2, "source only", [], [], []);
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps,
            [report], [], source, requirementInventory: requirements, featureSummaries: features);
        Assert.DoesNotContain(matrix.Features, item => item.Feature == "FEAT-5");
        Assert.DoesNotContain(matrix.Cells, item => item.Feature == "FEAT-5");

        var unknownObservation = observation with { Feature = "FEAT-99", Features = ["FEAT-99"] };
        var unknownReport = report with
        {
            Runs = [new ImportedRun(new string('B', 64), "unknown-run", [unknownObservation])
                { ValidationTarget = "portable" }]
        };
        var error = Assert.Throws<InvalidDataException>(() => ValidationMatrix.Build(
            fixture.Applicability, fixture.Targets, fixture.Gaps, [unknownReport], [], source,
            requirementInventory: requirements, featureSummaries: features));
        Assert.Contains("unknown feature", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-003")]
    public void Rejects_issue_only_run_even_when_other_evidence_passes()
    {
        using var fixture = new Fixture();
        var passing = fixture.Automated("passing", "Passed", "portable");
        var issueOnly = fixture.IssueOnly("aborted", "portable",
            new("test-run-completion", "Aborted", "The run aborted before its first test result."));

        var error = Assert.Throws<InvalidDataException>(() => ValidationMatrix.Build(
            fixture.Applicability, fixture.Targets, fixture.Gaps, [passing, issueOnly], []));

        Assert.Contains("aborted", error.Message, StringComparison.Ordinal);
        Assert.Contains("test-run-completion", error.Message, StringComparison.Ordinal);
        Assert.Contains("no test observations", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Automated_procedure_requires_a_matching_observation_in_addition_to_source_tests()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [new("App.Tests.Works(int)#0001", "Method", "", [])]);
        var run = fixture.Identified("run", "Passed", "portable", "App.Tests.Works", "App.Tests.Works");
        var procedure = new ValidationGap("FEAT-1-001", ValidationMethod.PortableAutomated,
            "`tests/check.sh`", "Team", "", "") { ValidationTargets = ["portable"] };
        var gaps = fixture.Gaps.Append(procedure).ToArray();
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, gaps, [run], [], source);
        Assert.Equal("Incomplete", Assert.Single(matrix.Cells, item => item.ValidationTarget == "portable").Status);
        var evidence = fixture.Write("procedure.json", """
            {"schemaVersion":1,"observations":[{"id":"job-1","requirement":"FEAT-1-001",
            "validationTarget":"portable","procedure":"tests/check.sh","timestamp":"2026-01-01T12:00:00Z",
            "artifact":"build-1","outcome":"Passed","producer":"CI"}]}
            """);
        matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, gaps, [run], [], source, [evidence, evidence]);
        Assert.Equal("Passed", Assert.Single(matrix.Cells, item => item.ValidationTarget == "portable").Status);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Unsupported_case_rendering_and_mismatched_metadata_do_not_become_passes()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [new("App.Tests.Works(int)#0001", "Inline", "", ["SomeEnum.Value"])]);
        var run = fixture.Identified("run", "Passed", "portable", "App.Tests.Works", "App.Tests.Works(value: Value)");
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [run], [], source);
        Assert.Equal("NotObserved", Assert.Single(matrix.Cells, item => item.ValidationTarget == "portable").Status);
        var differentRequirements = source.Tests[0] with { Requirements = ["FEAT-1-001", "FEAT-1-002"] };
        matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [run], [],
            source with { Tests = [differentRequirements] });
        var cell = Assert.Single(matrix.Cells, item => item.ValidationTarget == "portable");
        Assert.Equal("NotObserved", cell.Status);
        Assert.Single(cell.TestCompleteness!.UnmatchedObservations);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void A_manual_only_ledger_does_not_waive_the_requirement_source_tests()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [new("App.Tests.Works(int)#0001", "Method", "", [])]);
        var manual = fixture.Write("manual.json", ManualJson("one", "Passed"));
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [], [manual], source);
        Assert.Equal("Incomplete", Assert.Single(matrix.Cells, item => item.ValidationTarget == "azure").Status);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Procedure_evidence_rejects_conflicts_unknown_paths_and_duplicate_fields()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [new("App.Tests.Works(int)#0001", "Method", "", [])]);
        var gap = new ValidationGap("FEAT-1-001", ValidationMethod.PortableAutomated,
            "`SomeTests`, tests/check.sh", "Team", "", "") { ValidationTargets = ["portable"] };
        const string json = """
            {"schemaVersion":1,"observations":[{"id":"job-1","requirement":"FEAT-1-001",
            "validationTarget":"portable","procedure":"tests/check.sh","timestamp":"2026-01-01T12:00:00Z",
            "artifact":"build-1","outcome":"Passed"}]}
            """;
        var first = fixture.Write("one.json", json);
        var conflict = fixture.Write("two.json", json.Replace("\"Passed\"", "\"Failed\"", StringComparison.Ordinal));
        var unknown = fixture.Write("unknown.json", json.Replace("tests/check.sh", "tests/other.sh", StringComparison.Ordinal));
        var duplicate = fixture.Write("duplicate.json", json.Replace("\"schemaVersion\":1",
            "\"schemaVersion\":1,\"schemaVersion\":1", StringComparison.Ordinal));
        foreach (var paths in new[] { new[] { first, conflict }, new[] { unknown }, new[] { duplicate } })
            Assert.Throws<InvalidDataException>(() =>
                ValidationMatrix.Build(fixture.Applicability, fixture.Targets, [gap], [], [], source, paths));
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void One_test_can_cover_multiple_requirements_without_crossing_targets()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [new("App.Tests.Works(int)#0001", "Method", "", [])]);
        source = source with { Tests = [source.Tests[0] with { Requirements = ["FEAT-1-001", "FEAT-1-002"] }] };
        var applicability = new TargetApplicability(
            new Dictionary<string, IReadOnlySet<string>> { ["FEAT-1"] = fixture.Targets },
            new Dictionary<string, IReadOnlySet<string>> {
                ["FEAT-1-001"] = fixture.Targets, ["FEAT-1-002"] = fixture.Targets
            })
        {
            RequirementFeatures = new Dictionary<string, string> {
                ["FEAT-1-001"] = "FEAT-1", ["FEAT-1-002"] = "FEAT-1"
            }
        };
        var gaps = new[] { "FEAT-1-001", "FEAT-1-002" }.Select(requirement =>
            new ValidationGap(requirement, ValidationMethod.PortableAutomated, "Source", "Team", "", "")
                { ValidationTargets = ["azure", "portable"] }).ToArray();
        var portable = fixture.Identified("portable", "Passed", "portable",
            "App.Tests.Works", "App.Tests.Works", "FEAT-1-002");
        var matrix = ValidationMatrix.Build(applicability, fixture.Targets, gaps, [portable], [], source);
        Assert.All(matrix.Cells.Where(item => item.ValidationTarget == "portable"), cell => Assert.Equal("Passed", cell.Status));
        Assert.All(matrix.Cells.Where(item => item.ValidationTarget == "azure"), cell => Assert.Equal("NotObserved", cell.Status));
        var azure = fixture.Identified("azure", "Passed", "azure",
            "App.Tests.Works", "App.Tests.Works", "FEAT-1-002");
        matrix = ValidationMatrix.Build(applicability, fixture.Targets, gaps, [portable, azure], [], source);
        Assert.All(matrix.Cells, cell => Assert.Equal("Passed", cell.Status));
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Shared_test_observations_only_credit_applicable_requirements()
    {
        using var fixture = new Fixture();
        var source = Source("xUnit v2/v3", [new("App.Tests.Works(int)#0001", "Method", "", [])]);
        source = source with { Tests = [source.Tests[0] with { Requirements = ["FEAT-1-001", "FEAT-1-002"] }] };
        var applicability = new TargetApplicability(
            new Dictionary<string, IReadOnlySet<string>> { ["FEAT-1"] = fixture.Targets },
            new Dictionary<string, IReadOnlySet<string>> {
                ["FEAT-1-001"] = new HashSet<string>(["portable"], StringComparer.Ordinal),
                ["FEAT-1-002"] = new HashSet<string>(["azure"], StringComparer.Ordinal)
            })
        {
            RequirementFeatures = new Dictionary<string, string> {
                ["FEAT-1-001"] = "FEAT-1", ["FEAT-1-002"] = "FEAT-1"
            }
        };
        var gaps = new[] { ("FEAT-1-001", "portable"), ("FEAT-1-002", "azure") }
            .Select(item => new ValidationGap(item.Item1, ValidationMethod.PortableAutomated, "Source", "Team", "", "")
                { ValidationTargets = [item.Item2] }).ToArray();
        var portable = fixture.Identified("portable", "Passed", "portable",
            "App.Tests.Works", "App.Tests.Works", "FEAT-1-002");
        var matrix = ValidationMatrix.Build(applicability, fixture.Targets, gaps, [portable], [], source);
        Assert.Equal(2, matrix.Cells.Length);
        Assert.Equal("Passed", Assert.Single(matrix.Cells, cell => cell.Requirement == "FEAT-1-001").Status);
        Assert.Equal("NotObserved", Assert.Single(matrix.Cells, cell => cell.Requirement == "FEAT-1-002").Status);
        var azure = fixture.Identified("azure", "Passed", "azure",
            "App.Tests.Works", "App.Tests.Works", "FEAT-1-002");
        matrix = ValidationMatrix.Build(applicability, fixture.Targets, gaps, [portable, azure], [], source);
        Assert.All(matrix.Cells, cell => Assert.Equal("Passed", cell.Status));
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Feature_target_without_applicable_requirements_is_not_observed()
    {
        using var fixture = new Fixture();
        var applicability = new TargetApplicability(
            new Dictionary<string, IReadOnlySet<string>> { ["FEAT-1"] = fixture.Targets },
            new Dictionary<string, IReadOnlySet<string>> {
                ["FEAT-1-001"] = new HashSet<string>(["portable"], StringComparer.Ordinal)
            })
        {
            RequirementFeatures = new Dictionary<string, string> { ["FEAT-1-001"] = "FEAT-1" }
        };
        var source = Source("xUnit v2/v3", [new("App.Tests.Works(int)#0001", "Method", "", [])]);
        var run = fixture.Identified("portable", "Passed", "portable", "App.Tests.Works", "App.Tests.Works");
        var matrix = ValidationMatrix.Build(applicability, fixture.Targets, fixture.Gaps, [run], [], source);
        Assert.Single(matrix.Cells);
        Assert.Equal("Passed", Assert.Single(matrix.Features, item => item.ValidationTarget == "portable").Status);
        Assert.Equal("NotObserved", Assert.Single(matrix.Features, item => item.ValidationTarget == "azure").Status);
    }

    private static TraceabilityReport Source(string framework, IReadOnlyList<TraceabilityCase> cases)
    {
        var test = new TraceabilityTest("App.Tests.Works(int)", framework, "test.cs", 1, "FEAT-1",
            ["FEAT-1-001"], cases);
        return new(2, "source only", [test], [], []);
    }

    [Fact]
    [Trait("Requirement", "FEAT-10/FEAT-10-003")]
    [Trait("Requirement", "FEAT-10/FEAT-10-004")]
    public void Documented_observation_examples_match_declared_methods()
    {
        using var fixture = new Fixture();
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../docs/validation-targets.md"));
        var examples = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(path),
            @"```json\s*\r?\n([\s\S]*?)\r?\n```");
        Assert.Equal(2, examples.Count);
        var manual = fixture.Write("documented-manual.json", examples[0].Groups[1].Value);
        var procedure = fixture.Write("documented-procedure.json", examples[1].Groups[1].Value);
        var targets = new HashSet<string>(["portable"], StringComparer.Ordinal);
        var applicability = new TargetApplicability(
            new Dictionary<string, IReadOnlySet<string>> { ["FEAT-Example"] = targets },
            new Dictionary<string, IReadOnlySet<string>> { ["FEAT-Example-001"] = targets })
        {
            RequirementFeatures = new Dictionary<string, string> { ["FEAT-Example-001"] = "FEAT-Example" }
        };
        var gaps = new[]
        {
            new ValidationGap("FEAT-Example-001", ValidationMethod.Manual,
                "`procedures/check.md`", "Team", "", "") { ValidationTargets = ["portable"] },
            new ValidationGap("FEAT-Example-001", ValidationMethod.PortableAutomated,
                "`tests/check.sh`", "Team", "", "") { ValidationTargets = ["portable"] }
        };
        var source = new TraceabilityReport(2, "source only", [], [], []);

        var matrix = ValidationMatrix.Build(applicability, targets, gaps, [], [manual], source, [procedure]);
        var cell = Assert.Single(matrix.Cells);
        Assert.Equal("Passed", cell.Status);
        Assert.Equal(["manual", "procedure"], cell.Observations.Select(item => item.Kind));
        Assert.Empty(ValidationMatrix.VerificationProblems(matrix, targets));
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-003")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Matrix_keeps_targets_separate_and_retains_manual_evidence()
    {
        using var fixture = new Fixture();
        var report = fixture.Automated("one", "Passed", "portable");
        var manual = fixture.Write("manual.json", """
            {"schemaVersion":1,"observations":[{"id":"manual-1","requirement":"FEAT-1-001",
            "validationTarget":"azure","procedure":"procedures/check.md","procedureVersion":"1",
            "operator":"Tester","timestamp":"2026-01-01T12:00:00Z","artifact":"build-1","outcome":"Passed"}]}
            """);
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [report, report], [manual, manual]);
        var portable = Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "portable");
        var azure = Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "azure");
        Assert.Equal("Indeterminate", portable.Status);
        Assert.Equal("Passed", portable.ObservedStatus);
        Assert.Equal("Passed", azure.Status);
        Assert.Single(portable.Observations);
        Assert.Equal("build-1", Assert.Single(azure.Observations).Manual?.Artifact);
        Assert.Equal("Indeterminate", Assert.Single(matrix.Features, feature => feature.ValidationTarget == "portable").Status);
        Assert.Equal("Passed", Assert.Single(matrix.Features, feature => feature.ValidationTarget == "azure").Status);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Matrix_reports_missing_pending_and_conflicting_outcomes_without_fabricating_passes()
    {
        using var fixture = new Fixture();
        var passed = fixture.Automated("one", "Passed", "portable");
        var failed = fixture.Automated("two", "Failed", "portable");
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [passed, failed], []);
        Assert.Equal("Mixed", Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "portable").Status);
        Assert.Equal("ManualPending", Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "azure").Status);
        var missing = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, [], [], []);
        Assert.All(missing.Cells, cell => Assert.Equal("Missing", cell.Status));
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Skips_and_passes_restricted_to_another_target_do_not_cover_automated_methods()
    {
        using var fixture = new Fixture();
        var skipped = fixture.Automated("skipped", "Skipped", "portable");
        var restricted = fixture.Automated("restricted", "Passed", "portable", "azure");
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps,
            [skipped, restricted], []);
        var cell = Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "portable");
        Assert.Equal("NotObserved", cell.Status);
        Assert.Equal("NotObserved", cell.ObservedStatus);
        Assert.Contains(cell.Observations, item => item.Outcome == "Passed" && !item.CreditsCoverage);
    }

    [Theory]
    [InlineData("unknown", "procedures/check.md", "Passed")]
    [InlineData("azure", "procedures/wrong.md", "Passed")]
    [InlineData("azure", "procedures/check.md", "Imaginary")]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-003")]
    public void Rejects_manual_evidence_that_is_inapplicable_or_invalid(string target, string procedure, string outcome)
    {
        using var fixture = new Fixture();
        var manual = fixture.Write("manual.json", $$"""
            {"schemaVersion":1,"observations":[{"id":"one","requirement":"FEAT-1-001",
            "validationTarget":"{{target}}","procedure":"{{procedure}}","procedureVersion":"1",
            "operator":"Tester","timestamp":"2026-01-01T12:00:00Z","artifact":"build-1","outcome":"{{outcome}}"}]}
            """);
        Assert.Throws<InvalidDataException>(() =>
            ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [], [manual]));
    }

    [Theory]
    [InlineData("Skipped", "ManualPending")]
    [InlineData("NotExecuted", "ManualPending")]
    [InlineData("Unavailable", "Unavailable")]
    [InlineData("Other", "Indeterminate")]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-003")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Manual_outcomes_do_not_create_passes(string outcome, string expected)
    {
        using var fixture = new Fixture();
        var path = fixture.Write("manual.json", ManualJson("one", outcome));
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [], [path]);
        Assert.Equal(expected, Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "azure").Status);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-003")]
    [Trait("Requirement", "FEAT-10-004")]
    public void Multiple_manual_methods_and_waivers_remain_visible()
    {
        using var fixture = new Fixture();
        var path = fixture.Write("manual.json", ManualJson("one", "Passed"));
        var extra = new ValidationGap("FEAT-1-001", ValidationMethod.Manual,
            "`procedures/second.md`", "Team", "", "") { ValidationTargets = ["azure"] };
        var matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, [.. fixture.Gaps, extra], [], [path]);
        Assert.Equal("ManualPending", Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "azure").Status);
        var waiver = new ValidationGap("FEAT-1-001", ValidationMethod.Waived, "", "Team", "", "")
            { ValidationTargets = ["azure"] };
        matrix = ValidationMatrix.Build(fixture.Applicability, fixture.Targets, [.. fixture.Gaps, waiver], [], [path]);
        Assert.Equal("Waived", Assert.Single(matrix.Cells, cell => cell.ValidationTarget == "azure").Status);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-003")]
    public void Rejects_conflicting_manual_ids_and_duplicate_json_fields()
    {
        using var fixture = new Fixture();
        var first = fixture.Write("one.json", ManualJson("one", "Passed"));
        var conflicting = fixture.Write("two.json", ManualJson("one", "Failed"));
        Assert.Throws<InvalidDataException>(() =>
            ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [], [first, conflicting]));
        var duplicate = fixture.Write("duplicate.json",
            ManualJson("one", "Passed").Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"schemaVersion\":1", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() =>
            ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [], [duplicate]));
        var incomplete = fixture.Write("incomplete.json",
            ManualJson("one", "Passed").Replace("\"operator\":\"Tester\",", "", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() =>
            ValidationMatrix.Build(fixture.Applicability, fixture.Targets, fixture.Gaps, [], [incomplete]));
    }

    private static string ManualJson(string id, string outcome) => $$"""
        {"schemaVersion":1,"observations":[{"id":"{{id}}","requirement":"FEAT-1-001",
        "validationTarget":"azure","procedure":"procedures/check.md","procedureVersion":"1",
        "operator":"Tester","timestamp":"2026-01-01T12:00:00Z","artifact":"build-1","outcome":"{{outcome}}"}]}
        """;

    private sealed class Fixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetFullPath("."), "matrix-test-" + Guid.NewGuid().ToString("N"));
        public TargetApplicability Applicability { get; }
        public IReadOnlySet<string> Targets { get; }
        public ValidationGap[] Gaps { get; }

        public Fixture()
        {
            Directory.CreateDirectory(root);
            var targets = new HashSet<string>(["portable", "azure"], StringComparer.Ordinal);
            Targets = targets;
            Applicability = new(new Dictionary<string, IReadOnlySet<string>> { ["FEAT-1"] = targets },
                new Dictionary<string, IReadOnlySet<string>> { ["FEAT-1-001"] = targets })
            {
                RequirementFeatures = new Dictionary<string, string> { ["FEAT-1-001"] = "FEAT-1" }
            };
            Gaps =
            [
                new("FEAT-1-001", ValidationMethod.PortableAutomated, "Test", "Team", "", "")
                    { ValidationTargets = ["portable"] },
                new("FEAT-1-001", ValidationMethod.Manual, "`procedures/check.md`", "Team", "", "")
                    { ValidationTargets = ["azure"] }
            ];
        }

        public EvidenceReport Automated(string run, string outcome, string target, string? restriction = null)
        {
            var metadata = restriction is null ? "" : $"<Property Name=\"ValidationTarget\" Value=\"{restriction}\"/>";
            var path = Write(run + ".trx", $$"""
                <TestRun id="{{run}}" name="Mauve Governance test run"><TestDefinitions><UnitTest id="a" name="a"><Properties>
                <Property Name="Feature" Value="FEAT-1"/><Property Name="Requirement" Value="FEAT-1-001"/>
                {{metadata}}</Properties><TestMethod className="App.Tests.Works"/></UnitTest></TestDefinitions><Results>
                <UnitTestResult testId="a" testName="a" outcome="{{outcome}}"/></Results></TestRun>
                """);
            return TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, path, target);
        }

        public EvidenceReport Identified(string run, string outcome, string target, string identity, string display,
            params string[] otherRequirements)
            => IdentifiedCore(run, outcome, target, identity, display, otherRequirements, null);

        public EvidenceReport IdentifiedWithIssue(string run, string outcome, string target, string identity,
            string display, RunIssue issue)
            => IdentifiedCore(run, outcome, target, identity, display, [], [issue]);

        public EvidenceReport IssueOnly(string run, string target, RunIssue issue)
        {
            var details = System.Security.SecurityElement.Escape(issue.Details) ??
                throw new InvalidDataException("Missing issue details.");
            var path = Write(run + ".trx", $$"""
                <TestRun id="{{run}}" name="Mauve Governance test run"><ResultSummary>
                <RunInfos><RunInfo outcome="{{issue.Outcome}}" kind="{{issue.Kind}}">
                <Text>{{details}}</Text></RunInfo></RunInfos></ResultSummary></TestRun>
                """);
            return TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, path, target);
        }

        private EvidenceReport IdentifiedCore(string run, string outcome, string target, string identity,
            string display, string[] otherRequirements, RunIssue[]? issues)
        {
            identity = System.Security.SecurityElement.Escape(identity) ?? throw new InvalidDataException("Missing identity.");
            display = System.Security.SecurityElement.Escape(display) ?? throw new InvalidDataException("Missing display name.");
            var extra = string.Concat(otherRequirements.Select(requirement =>
                $"<Property Name=\"Requirement\" Value=\"{System.Security.SecurityElement.Escape(requirement)}\"/>"));
            var runIssueXml = issues is null ? "" : string.Concat(issues.Select(issue =>
                $"<RunInfo outcome=\"{(issue.Outcome == "Failed" ? "Error" : issue.Outcome)}\" kind=\"{issue.Kind}\">" +
                $"<Text>{System.Security.SecurityElement.Escape(issue.Details)}</Text></RunInfo>"));
            var resultSummary = issues is null ? "" : $"<ResultSummary><RunInfos>{runIssueXml}</RunInfos></ResultSummary>";
            var path = Write(run + ".trx", $$"""
                <TestRun id="{{run}}" name="Mauve Governance test run"><TestDefinitions>
                <UnitTest id="a" name="{{display}}"><Properties><Property Name="Feature" Value="FEAT-1"/>
                <Property Name="Requirement" Value="FEAT-1-001"/>{{extra}}</Properties>
                <TestMethod className="{{identity}}"/></UnitTest></TestDefinitions><Results>
                <UnitTestResult testId="a" testName="{{display}}" outcome="{{outcome}}"/></Results>{{resultSummary}}</TestRun>
                """);
            return TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, path, target);
        }

        public string Write(string name, string content)
        {
            var path = Path.Combine(root, name);
            File.WriteAllText(path, content);
            return path;
        }

        public void Dispose() => Directory.Delete(root, recursive: true);
    }
}
