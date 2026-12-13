using System.Security;
using System.Text;
using System.Text.Json.Nodes;

namespace Mauve.Governance.TestResults.Tests;

public sealed class TrxEvidenceTests
{
    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Combined_runner_requirement_declares_feature_without_inventing_metadata()
    {
        using var fixtures = new Fixtures();
        var content = Trx("combined", ("a", "FEAT-01", "Passed", "FEAT-01-001"))
            .Replace("<Property Name=\"Feature\" Value=\"FEAT-01\"/>", "", StringComparison.Ordinal)
            .Replace("Value=\"FEAT-01-001\"", "Value=\"FEAT-01/FEAT-01-001 Descriptive title\"",
                StringComparison.Ordinal);
        var report = Import(TrxEvidence.EmptyIdentified, fixtures.Write("combined.trx", content));
        Assert.Equal("FEAT-01", Assert.Single(report.Features).Id);
        Assert.Equal("FEAT-01-001", Assert.Single(report.Requirements).Id);
        var test = Assert.Single(Assert.Single(report.Runs).Tests);
        Assert.Equal("FEAT-01", test.Feature);
        Assert.Equal("FEAT-01-001", Assert.Single(test.Requirements));
    }

    [Theory]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    [InlineData("/", false, false)]
    [InlineData("|", false, false)]
    [InlineData("/", true, false)]
    [InlineData("|", true, false)]
    [InlineData("/", false, true)]
    [InlineData("|", false, true)]
    [InlineData("/", true, true)]
    [InlineData("|", true, true)]
    public void Combined_runner_requirement_enforces_feature_length(string separator, bool separateFeature, bool unobserved)
    {
        using var fixtures = new Fixtures();
        foreach (var suffixLength in new[] { 128, 129 })
        {
            var owner = "FEAT-" + new string('A', suffixLength);
            var content = Trx("combined-length",
                    ("a", "FEAT-01", "Passed", "FEAT-01-001"),
                    ("b", "FEAT-02", "Passed", "FEAT-02-001"))
                .Replace("Value=\"FEAT-01-001\"", $"Value=\"{owner}{separator}REQ-1\"",
                    StringComparison.Ordinal);
            if (!separateFeature)
            {
                content = content.Replace("<Property Name=\"Feature\" Value=\"FEAT-01\"/>", "",
                    StringComparison.Ordinal);
            }
            if (unobserved)
            {
                content = content.Replace("<UnitTestResult testId=\"a\" testName=\"a\" outcome=\"Passed\"/>", "",
                    StringComparison.Ordinal);
            }
            var path = fixtures.Write("combined-length.trx", content);
            if (suffixLength == 128)
            {
                var report = Import(TrxEvidence.EmptyIdentified, path);
                Assert.Equal(!unobserved, report.Features.Any(feature => feature.Id == owner));
            }
            else
            {
                Assert.Throws<InvalidDataException>(() => Import(TrxEvidence.EmptyIdentified, path));
            }
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Merge_is_additive_order_independent_and_deduplicates_identical_trx()
    {
        using var fixtures = new Fixtures();
        var first = fixtures.Write("first.trx", Trx("scenario-1",
            ("a", "FEAT-01", "Passed", "FEAT-01-001"),
            ("b", "FEAT-02", "Passed", "FEAT-02-001"),
            ("c", "FEAT-03", "Skipped", "FEAT-03-001")));
        var second = fixtures.Write("second.trx", Trx("scenario-2",
            ("a", "FEAT-01", "Skipped", "FEAT-01-001"),
            ("b", "FEAT-02", "Skipped", "FEAT-02-001"),
            ("c", "FEAT-03", "Failed", "FEAT-03-001")));
        var forward = Import(Import(TrxEvidence.EmptyIdentified, first), second);
        var reverse = Import(Import(TrxEvidence.EmptyIdentified, second), first);

        Assert.Equal(new[] { "Passed", "Passed", "Failed" },
            forward.Features.Select(static feature => feature.Status));
        Assert.Equal(forward, Import(forward, first));
        Assert.Equal(forward.Features, reverse.Features);
        Assert.Equal("Failed", Assert.Single(forward.Requirements,
            static item => item.Id == "FEAT-03-001").Status);

        var report = Path.Combine(fixtures.Root, "report.json");
        TrxEvidence.Save(forward, report);
        Assert.Equal(forward.Features, TrxEvidence.LoadReport(report).Features);
        Assert.Equal(2, TrxEvidence.LoadReport(report).Runs.Length);
        var third = fixtures.Write("third.trx", Trx("scenario-3",
            ("c", "FEAT-03", "Passed", "FEAT-03-001")));
        var extended = Import(TrxEvidence.LoadReport(report), third);
        Assert.Equal("Mixed", Assert.Single(extended.Features,
            static item => item.Id == "FEAT-03").Status);
        TrxEvidence.Save(extended, report);
        Assert.Equal(3, TrxEvidence.LoadReport(report).Runs.Length);
    }

    [Theory]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-002")]
    [InlineData("Passed", "Failed", "Mixed")]
    [InlineData("Passed", "Timeout", "Indeterminate")]
    [InlineData("Failed", "Timeout", "Failed")]
    [InlineData("Skipped", "NotExecuted", "NotObserved")]
    [InlineData("Passed", "Skipped", "Passed")]
    public void Merge_preserves_outcome_flags(string firstOutcome, string secondOutcome, string expected)
    {
        using var fixtures = new Fixtures();
        var first = fixtures.Write("first.trx", Trx("one", ("a", "FEAT-01", firstOutcome, "FEAT-01-001")));
        var second = fixtures.Write("second.trx", Trx("two", ("a", "FEAT-01", secondOutcome, "FEAT-01-001")));
        var merged = Import(Import(TrxEvidence.EmptyIdentified, first), second);

        Assert.Equal(expected, Assert.Single(merged.Features).Status);
        Assert.Equal(expected, Assert.Single(merged.Requirements).Status);
        Assert.Equal(expected, Assert.Single(merged.Tests).Status);
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-002")]
    public void Indeterminate_keeps_prior_pass_for_later_failure()
    {
        using var fixtures = new Fixtures();
        var report = TrxEvidence.EmptyIdentified;
        foreach (var (index, outcome) in new[] { "Passed", "Timeout", "Failed" }.Index())
        {
            var file = fixtures.Write($"{index}.trx", Trx($"run-{index}",
                ("a", "FEAT-01", outcome, "FEAT-01-001")));
            report = Import(report, file);
        }

        Assert.Equal("Mixed", Assert.Single(report.Features).Status);
        Assert.Equal(1, Assert.Single(report.Features).Other);
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Allows_consumer_selected_feature_identifiers()
    {
        using var fixtures = new Fixtures();
        var file = fixtures.Write("single-digit.trx", Trx("one",
            ("a", "FEAT-1", "Passed", "FEAT-1-001")));
        Assert.Equal("FEAT-1", Assert.Single(Import(TrxEvidence.EmptyIdentified, file).Features).Id);
        var named = fixtures.Write("named.trx", Trx("two",
            ("a", "FEAT-Checkout", "Passed", "FEAT-Checkout-001")));
        Assert.Equal("FEAT-Checkout",
            Assert.Single(Import(TrxEvidence.EmptyIdentified, named).Features).Id);
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Rejects_missing_metadata_and_external_entities()
    {
        using var fixtures = new Fixtures();
        var missing = fixtures.Write("missing.trx",
            "<TestRun id=\"one\"><TestDefinitions><UnitTest id=\"a\" name=\"a\"/></TestDefinitions>" +
            "<Results><UnitTestResult testId=\"a\" testName=\"a\" outcome=\"Passed\"/></Results></TestRun>");
        Assert.Throws<InvalidDataException>(() => Import(TrxEvidence.EmptyIdentified, missing));

        var hostile = fixtures.Write("hostile.trx",
            "<!DOCTYPE TestRun [<!ENTITY x SYSTEM \"file:///etc/passwd\">]>" +
            "<TestRun id=\"&x;\"/>");
        Assert.Throws<System.Xml.XmlException>(() => Import(TrxEvidence.EmptyIdentified, hostile));
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Target_restricted_tests_are_imported_with_the_requested_target()
    {
        using var fixtures = new Fixtures();
        var file = fixtures.Write("target.trx", Trx("target-run",
            ("a", "FEAT-01", "Passed", "FEAT-01-001"))
            .Replace("</Properties>", "<Property Name=\"ValidationTarget\" Value=\"portable\"/></Properties>",
                StringComparison.Ordinal));
        var report = Import(TrxEvidence.EmptyIdentified, file, "portable");
        Assert.Equal(["portable"], Assert.Single(Assert.Single(report.Runs).Tests).ValidationTargets!);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-002")]
    public void Targeted_import_keeps_outcomes_separate_and_rejects_relabelled_runs()
    {
        using var fixtures = new Fixtures();
        var first = fixtures.Write("portable.trx", Trx("run-1", ("a", "FEAT-01", "Passed", "FEAT-01-001"))
            .Replace("</Properties>", "<Property Name=\"ValidationTarget\" Value=\"portable\"/></Properties>",
                StringComparison.Ordinal));
        var second = fixtures.Write("azure.trx", Trx("run-2", ("a", "FEAT-01", "Failed", "FEAT-01-001")));
        var report = Import(TrxEvidence.EmptyIdentified, first, "portable");
        report = Import(report, second, "azure");
        Assert.Equal("Passed", Assert.Single(report.Requirements, item => item.ValidationTarget == "portable").Status);
        Assert.Equal("Failed", Assert.Single(report.Requirements, item => item.ValidationTarget == "azure").Status);
        var restrictions = Assert.Single(report.Runs, run => run.ValidationTarget == "portable").Tests[0].ValidationTargets;
        Assert.NotNull(restrictions);
        Assert.Equal(["portable"], restrictions);
        Assert.Equal(report, Import(report, first, "portable"));
        Assert.Throws<InvalidDataException>(() => Import(report, first, "azure"));
        var path = Path.Combine(fixtures.Root, "targeted.json");
        TrxEvidence.Save(report, path);
        Assert.Equal(report.Features, TrxEvidence.LoadReport(path).Features);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-002")]
    public void Schema_three_import_preserves_runner_identity()
    {
        using var fixtures = new Fixtures();
        var content = Trx("identified", ("a", "FEAT-01", "Passed", "FEAT-01-001"))
            .Replace("<TestMethod className=\"App.Tests.Works\"/>",
                "<TestMethod className=\"App.Tests.Works(42)\" codeBase=\"C:\\build\\App.Tests.dll\" " +
                "adapterTypeName=\"executor://adapter/\"/>",
                StringComparison.Ordinal);
        var file = fixtures.Write("identified.trx", content);
        var identified = TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, file, "portable");
        Assert.Equal(3, identified.SchemaVersion);
        Assert.Equal("App.Tests.Works(42)", Assert.Single(Assert.Single(identified.Runs).Tests).RunnerFullyQualifiedName);
        Assert.Equal("App.Tests", Assert.Single(Assert.Single(identified.Runs).Tests).RunnerAssemblyName);
        Assert.Equal("executor://adapter/", Assert.Single(Assert.Single(identified.Runs).Tests).RunnerExecutorUri);
        Assert.Equal(identified, TrxEvidence.AddIdentifiedTrx(identified, file, "portable"));
        var path = Path.Combine(fixtures.Root, "identified.json");
        TrxEvidence.Save(identified, path);
        Assert.Equal("App.Tests.Works(42)",
            Assert.Single(Assert.Single(TrxEvidence.LoadReport(path).Runs).Tests).RunnerFullyQualifiedName);
        Assert.Equal("App.Tests", Assert.Single(Assert.Single(TrxEvidence.LoadReport(path).Runs).Tests).RunnerAssemblyName);
        Assert.DoesNotContain("C:\\\\build", File.ReadAllText(path), StringComparison.Ordinal);

    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-003")]
    public void Mtp_trx_without_governance_logger_name_preserves_identity_and_metadata()
    {
        using var fixtures = new Fixtures();
        var content = Trx("mtp-run", ("a", "FEAT-01", "Passed", "FEAT-01-001"))
            .Replace("<TestRun id=\"mtp-run\" name=\"Mauve Governance test run\">",
                "<TestRun id=\"mtp-run\" name=\"dotnet test report-trx\">",
                StringComparison.Ordinal)
            .Replace("<TestMethod className=\"App.Tests.Works\"/>",
                "<TestMethod className=\"App.Tests.Works\" name=\"Works\" " +
                "codeBase=\"/app/App.Tests.exe\" adapterTypeName=\"executor://MSTest.Sdk/4.5.1\"/>",
                StringComparison.Ordinal);
        var file = fixtures.Write("mtp.trx", content);

        var report = TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, file, "portable");

        var run = Assert.Single(report.Runs);
        Assert.Equal("mtp-run", run.RunId);
        var test = Assert.Single(run.Tests);
        Assert.Equal("App.Tests.Works", test.RunnerFullyQualifiedName);
        Assert.Equal("App.Tests", test.RunnerAssemblyName);
        Assert.Equal("executor://MSTest.Sdk/4.5.1", test.RunnerExecutorUri);
        Assert.Equal("FEAT-01", test.Feature);
        Assert.Equal("FEAT-01-001", Assert.Single(test.Requirements));
    }

    [Theory]
    [InlineData("Failed", "Failed", 1, 1, "Failed")]
    [InlineData("Passed", "Failed", 0, 1, "Mixed")]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Identified_import_retains_run_completion_failures_separately_from_test_results(
        string testOutcome, string issueOutcome, int expectedTestFailures, int expectedRunIssues, string expectedStatus)
    {
        using var fixtures = new Fixtures();
        var content = Trx("cleanup-run", ("a", "FEAT-01", testOutcome, "FEAT-01-001"))
            .Replace("<TestMethod className=\"App.Tests.Works\"/>",
                "<TestMethod className=\"App.Tests.Works\" codeBase=\"App.Tests.dll\" " +
                "adapterTypeName=\"executor://adapter/\"/>", StringComparison.Ordinal)
            .Replace("</TestRun>",
                $"<ResultSummary outcome=\"Error\"><RunInfos><RunInfo outcome=\"{issueOutcome}\" kind=\"assembly-cleanup\">" +
                "<Text>Assembly cleanup failed: fixture exception details</Text></RunInfo></RunInfos></ResultSummary></TestRun>",
                StringComparison.Ordinal);
        var file = fixtures.Write("cleanup.trx", content);
        var report = TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, file, "portable");

        var run = Assert.Single(report.Runs);
        Assert.Single(run.Tests);
        var issue = Assert.Single(run.Issues!);
        Assert.Equal("assembly-cleanup", issue.Kind);
        Assert.Equal("Failed", issue.Outcome);
        Assert.Contains("Assembly cleanup failed", issue.Details);
        var feature = Assert.Single(report.Features);
        Assert.Equal(expectedTestFailures, feature.Failed);
        Assert.Equal(expectedRunIssues, feature.RunIssues);
        Assert.Equal(expectedRunIssues, feature.FailedRunIssues);
        Assert.Equal(expectedStatus, feature.Status);
        Assert.Equal(expectedTestFailures, Assert.Single(report.Requirements).Failed);
        Assert.Equal(expectedRunIssues, Assert.Single(report.Requirements).RunIssues);
        Assert.Equal(testOutcome, Assert.Single(report.Tests).Status);
        Assert.Equal(report, TrxEvidence.AddIdentifiedTrx(report, file, "portable"));

        var path = Path.Combine(fixtures.Root, "cleanup.json");
        TrxEvidence.Save(report, path);
        var loaded = TrxEvidence.LoadReport(path);
        Assert.Equal(report.Features, loaded.Features);
        Assert.Equal(report.Requirements, loaded.Requirements);
        Assert.Equal(report.Tests, loaded.Tests);
        Assert.Equal("assembly-cleanup", Assert.Single(Assert.Single(loaded.Runs).Issues!).Kind);
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Identified_import_rejects_missing_or_oversized_run_issue_details()
    {
        using var fixtures = new Fixtures();
        var prefix = Trx("cleanup-run", ("a", "FEAT-01", "Failed", "FEAT-01-001"))
            .Replace("</TestRun>", "", StringComparison.Ordinal);
        foreach (var details in new[] { "", new string('x', 4097) })
        {
            var file = fixtures.Write("invalid-cleanup.trx", prefix +
                $"<ResultSummary outcome=\"Error\"><RunInfos><RunInfo outcome=\"Error\"><Text>{details}</Text></RunInfo></RunInfos></ResultSummary></TestRun>");
            Assert.Throws<InvalidDataException>(() =>
                TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, file, "portable"));
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-002")]
    public void Identified_report_rejects_missing_identity_after_serialization()
    {
        using var fixtures = new Fixtures();
        var content = Trx("identified", ("a", "FEAT-01", "Passed", "FEAT-01-001"));
        var file = fixtures.Write("identified.trx", content);
        var report = TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, file, "portable");
        var path = Path.Combine(fixtures.Root, "identified.json");
        TrxEvidence.Save(report, path);
        var json = File.ReadAllText(path);
        Assert.Contains("\"RunnerFullyQualifiedName\":\"App.Tests.Works\"", json, StringComparison.Ordinal);
        File.WriteAllText(path, json.Replace("\"RunnerFullyQualifiedName\":\"App.Tests.Works\",", "",
            StringComparison.Ordinal).Replace(",\"RunnerFullyQualifiedName\":\"App.Tests.Works\"", "",
            StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => TrxEvidence.LoadReport(path));
        File.WriteAllText(path, json.Replace("\"RunnerFullyQualifiedName\":\"App.Tests.Works\"",
            "\"RunnerFullyQualifiedName\":\"App.Tests.Other\",\"RunnerFullyQualifiedName\":\"App.Tests.Works\"",
            StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => TrxEvidence.LoadReport(path));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Rejects_legacy_report_schemas(int schemaVersion)
    {
        using var fixtures = new Fixtures();
        var trx = fixtures.Write("valid.trx", Trx("run",
            ("a", "FEAT-01", "Passed", "FEAT-01-001")));
        var path = Path.Combine(fixtures.Root, "report.json");
        TrxEvidence.Save(Import(TrxEvidence.EmptyIdentified, trx), path);
        var json = File.ReadAllText(path);
        Assert.Contains("\"SchemaVersion\":3", json, StringComparison.Ordinal);
        File.WriteAllText(path, json.Replace("\"SchemaVersion\":3",
            $"\"SchemaVersion\":{schemaVersion}", StringComparison.Ordinal));

        Assert.Throws<InvalidDataException>(() => TrxEvidence.LoadReport(path));
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-002")]
    public void Identified_import_rejects_missing_ambiguous_or_oversized_identities()
    {
        using var fixtures = new Fixtures();
        var baseTrx = Trx("identified", ("a", "FEAT-01", "Passed", "FEAT-01-001"));
        var governance = baseTrx;
        foreach (var content in new[]
        {
            governance.Replace("<TestMethod className=\"App.Tests.Works\"/>", "", StringComparison.Ordinal),
            governance.Replace("className=\"App.Tests.Works\"", "className=\"\"", StringComparison.Ordinal),
            governance.Replace("<TestMethod className=\"App.Tests.Works\"/>",
                "<TestMethod className=\"App.Test\"/><TestMethod className=\"App.Other\"/>",
                StringComparison.Ordinal),
            governance.Replace("className=\"App.Tests.Works\"", $"className=\"{new string('x', 4097)}\"",
                StringComparison.Ordinal)
        })
        {
            var file = fixtures.Write("invalid-identity.trx", content);
            Assert.Throws<InvalidDataException>(() =>
                TrxEvidence.AddIdentifiedTrx(TrxEvidence.EmptyIdentified, file, "portable"));
        }
    }

    [Theory]
    [InlineData("Passed", "NotObserved")]
    [InlineData("Failed", "Failed")]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-002")]
    public void Target_restrictions_do_not_credit_a_pass_on_another_target(string outcome, string expected)
    {
        using var fixtures = new Fixtures();
        var trx = fixtures.Write("restricted.trx", Trx("run", ("a", "FEAT-01", outcome, "FEAT-01-001"))
            .Replace("</Properties>", "<Property Name=\"ValidationTarget\" Value=\"portable\"/></Properties>",
                StringComparison.Ordinal));
        var report = Import(TrxEvidence.EmptyIdentified, trx, "azure");
        Assert.Equal(expected, Assert.Single(report.Requirements).Status);
        Assert.Equal(outcome, Assert.Single(Assert.Single(report.Runs).Tests).Outcome);
    }

    [Fact]
    [Trait("Feature", "FEAT-10")]
    [Trait("Requirement", "FEAT-10-002")]
    public void Targeted_import_rejects_duplicate_or_invalid_test_targets()
    {
        using var fixtures = new Fixtures();
        var trx = Trx("run", ("a", "FEAT-01", "Passed", "FEAT-01-001"));
        foreach (var properties in new[]
        {
            "<Property Name=\"ValidationTarget\" Value=\"bad target\"/>",
            "<Property Name=\"ValidationTarget\" Value=\"portable\"/><Property Name=\"ValidationTarget\" Value=\"portable\"/>"
        })
        {
            var file = fixtures.Write("invalid.trx", trx.Replace("</Properties>", properties + "</Properties>",
                StringComparison.Ordinal));
            Assert.Throws<InvalidDataException>(() => Import(TrxEvidence.EmptyIdentified, file, "portable"));
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-003")]
    public void Reads_schema_property_key_and_value_without_accepting_missing_feature()
    {
        using var fixtures = new Fixtures();
        const string prefix = "<TestRun id=\"schema\" name=\"Mauve Governance test run\"><TestDefinitions>" +
            "<UnitTest id=\"a\" name=\"a\"><Properties>";
        const string suffix = "</Properties><TestMethod className=\"App.Tests.Works\"/></UnitTest>" +
            "</TestDefinitions><Results>" +
            "<UnitTestResult testId=\"a\" testName=\"a\" outcome=\"Passed\"/></Results></TestRun>";
        var valid = fixtures.Write("schema.trx", prefix +
            "<Property><Key>Feature</Key><Value>FEAT-01</Value></Property>" +
            "<Property><Key>Requirement</Key><Value>FEAT-01-001</Value></Property>" + suffix);
        Assert.Equal("FEAT-01", Assert.Single(
            Import(TrxEvidence.EmptyIdentified, valid).Features).Id);

        var missing = fixtures.Write("missing-schema.trx", prefix +
            "<Property><Key>Requirement</Key><Value>FEAT-01-001</Value></Property>" + suffix);
        Assert.Throws<InvalidDataException>(() => Import(TrxEvidence.EmptyIdentified, missing));
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Rejects_report_with_inconsistent_aggregates()
    {
        using var fixtures = new Fixtures();
        var trx = fixtures.Write("first.trx", Trx("run", ("a", "FEAT-01", "Passed", "FEAT-01-001")));
        var path = Path.Combine(fixtures.Root, "report.json");
        TrxEvidence.Save(Import(TrxEvidence.EmptyIdentified, trx), path);
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"Passed\"", "\"Failed\"", StringComparison.Ordinal));
        Assert.Throws<InvalidDataException>(() => TrxEvidence.LoadReport(path));
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Rejects_legacy_report_requirement_owned_by_another_feature()
    {
        using var fixtures = new Fixtures();
        var trx = fixtures.Write("legacy.trx", Trx("run", ("a", "FEAT-01", "Passed", "FEAT-01-001")));
        var path = Path.Combine(fixtures.Root, "report.json");
        TrxEvidence.Save(Import(TrxEvidence.EmptyIdentified, trx), path);

        var report = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var test = report["Runs"]![0]!["Tests"]![0]!.AsObject();
        test.Remove("RequirementLinks");
        test["Requirements"] = new JsonArray(JsonValue.Create("FEAT-02-001"));
        report["Requirements"]![0]!.AsObject()["Id"] = "FEAT-02-001";
        File.WriteAllText(path, report.ToJsonString());

        Assert.Throws<InvalidDataException>(() => TrxEvidence.LoadReport(path));
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-001")]
    public void Rejects_report_requirements_that_disagree_with_requirement_links()
    {
        using var fixtures = new Fixtures();
        var trx = fixtures.Write("paired.trx",
            Trx("run", ("a", "FEAT-01", "Passed", "FEAT-01-001"))
                .Replace("Value=\"FEAT-01-001\"", "Value=\"FEAT-01|CUSTOM-001\"", StringComparison.Ordinal));
        var path = Path.Combine(fixtures.Root, "report.json");
        TrxEvidence.Save(Import(TrxEvidence.EmptyIdentified, trx), path);

        var report = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        report["Runs"]![0]!["Tests"]![0]!.AsObject()["Requirements"] =
            new JsonArray(JsonValue.Create("OTHER-001"));
        File.WriteAllText(path, report.ToJsonString());

        Assert.Throws<InvalidDataException>(() => TrxEvidence.LoadReport(path));
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-002")]
    public void Rejects_same_run_id_with_conflicting_content()
    {
        using var fixtures = new Fixtures();
        var first = fixtures.Write("first.trx", Trx("same-run",
            ("a", "FEAT-01", "Passed", "FEAT-01-001")));
        var second = fixtures.Write("second.trx", Trx("same-run",
            ("a", "FEAT-01", "Failed", "FEAT-01-001")));
        var report = Import(TrxEvidence.EmptyIdentified, first);
        Assert.Throws<InvalidDataException>(() => Import(report, second));
    }

    private static string Trx(
        string run,
        params (string Id, string Feature, string Outcome, string Requirement)[] tests)
    {
        var xml = new StringBuilder(
            $"<TestRun id=\"{run}\" name=\"Mauve Governance test run\"><TestDefinitions>");
        foreach (var test in tests)
        {
            xml.Append($"<UnitTest id=\"{test.Id}\" name=\"{test.Id}\"><Properties>")
                .Append($"<Property Name=\"Feature\" Value=\"{test.Feature}\"/>")
                .Append($"<Property Name=\"Requirement\" Value=\"{test.Requirement}\"/>")
                .Append("</Properties><TestMethod className=\"App.Tests.Works\"/></UnitTest>");
        }

        xml.Append("</TestDefinitions><Results>");
        foreach (var test in tests)
        {
            xml.Append($"<UnitTestResult testId=\"{test.Id}\" testName=\"{test.Id}\" outcome=\"{SecurityElement.Escape(test.Outcome)}\"/>");
        }

        return xml.Append("</Results></TestRun>").ToString();
    }

    private static EvidenceReport Import(EvidenceReport existing, string path, string target = "portable") =>
        TrxEvidence.AddIdentifiedTrx(existing, path, target);

    private sealed class Fixtures : IDisposable
    {
        public string Root { get; } = Path.Combine(Directory.GetCurrentDirectory(),
            "artifacts", $"governance-testresults-{Guid.NewGuid():N}");

        public Fixtures() => Directory.CreateDirectory(Root);

        public string Write(string name, string content)
        {
            var path = Path.Combine(Root, name);
            File.WriteAllText(path, content);
            return path;
        }

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
