using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Mauve.Governance.Testing.TrxLogger;
using Microsoft.VisualStudio.TestPlatform.ObjectModel;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Client;
using Microsoft.VisualStudio.TestPlatform.ObjectModel.Logging;
using Xunit;

namespace Mauve.Governance.Testing.TrxLogger.Tests;

public sealed class GovernanceTrxLoggerTests
{
    private sealed class LoggerEvents : TestLoggerEvents
    {
        public override event EventHandler<TestRunMessageEventArgs>? TestRunMessage { add { } remove { } }
        public override event EventHandler<TestResultEventArgs>? TestResult { add { } remove { } }
        public override event EventHandler<TestRunCompleteEventArgs>? TestRunComplete { add { } remove { } }
        public override event EventHandler<TestRunStartEventArgs>? TestRunStart { add { } remove { } }
        public override event EventHandler<TestRunMessageEventArgs>? DiscoveryMessage { add { } remove { } }
        public override event EventHandler<DiscoveryStartEventArgs>? DiscoveryStart { add { } remove { } }
        public override event EventHandler<DiscoveredTestsEventArgs>? DiscoveredTests { add { } remove { } }
        public override event EventHandler<DiscoveryCompleteEventArgs>? DiscoveryComplete { add { } remove { } }
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-003")]
    public void Rejects_more_than_bounded_result_count()
    {
        var logger = new GovernanceTrxLogger();
        var result = Result();
        for (var index = 0; index < GovernanceTrxLogger.MaximumResults; index++)
        {
            logger.Record(result);
        }

        Assert.StartsWith("MG-GOV-TRX-0001:", Assert.Throws<InvalidDataException>(
            () => logger.Record(result)).Message);
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-003")]
    public void Rejects_large_or_excessive_metadata()
    {
        var logger = new GovernanceTrxLogger();
        var oversized = Result();
        oversized.TestCase.Traits.Add(new Trait("Requirement",
            new string('x', GovernanceTrxLogger.MaximumFieldLength + 1)));
        Assert.StartsWith("MG-GOV-TRX-0002:", Assert.Throws<InvalidDataException>(
            () => logger.Record(oversized)).Message);

        var excessive = Result();
        for (var index = 0; index < GovernanceTrxLogger.MaximumTraits; index++)
        {
            excessive.TestCase.Traits.Add(new Trait("Other", index.ToString()));
        }
        Assert.StartsWith("MG-GOV-TRX-0002:", Assert.Throws<InvalidDataException>(
            () => logger.Record(excessive)).Message);
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-003")]
    public void Rejects_conflicting_traits_for_same_id_but_allows_order_only_difference()
    {
        var logger = new GovernanceTrxLogger();
        var first = Result();
        first.TestCase.Traits.Add(new Trait("Requirement", "FEAT-03-003"));
        logger.Record(first);

        var reordered = Result(includeFeature: false);
        reordered.TestCase.Traits.Add(new Trait("Requirement", "FEAT-03-003"));
        reordered.TestCase.Traits.Add(new Trait("Feature", "FEAT-03"));
        logger.Record(reordered);

        var changed = Result();
        changed.TestCase.Traits.Add(new Trait("Requirement", "FEAT-03-004"));
        Assert.StartsWith("MG-GOV-TRX-0003:", Assert.Throws<InvalidDataException>(
            () => logger.Record(changed)).Message);
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-003")]
    public void Detects_conflicting_validation_target_traits_for_the_same_test()
    {
        var logger = new GovernanceTrxLogger();
        var first = Result();
        first.TestCase.Traits.Add(new Trait("ValidationTarget", "portable"));
        logger.Record(first);
        var second = Result();
        second.TestCase.Traits.Add(new Trait("ValidationTarget", "azure"));
        Assert.StartsWith("MG-GOV-TRX-0003:", Assert.Throws<InvalidDataException>(
            () => logger.Record(second)).Message);
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-003")]
    public void Writes_run_completion_failure_separately_from_test_results()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-trx-{Guid.NewGuid():N}");
        try
        {
            var logger = new GovernanceTrxLogger();
            logger.Initialize(new LoggerEvents(), directory);
            var result = Result();
            result.Outcome = TestOutcome.Failed;
            logger.Record(result);
            logger.RecordRunCompletion(
                new InvalidOperationException("Assembly cleanup failed: fixture details."),
                canceled: false, aborted: false);
            logger.Write();

            var file = Assert.Single(Directory.GetFiles(directory, "governance-*.trx"));
            XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
            var document = XDocument.Load(file);
            var testResult = Assert.Single(document.Descendants(ns + "UnitTestResult"));
            Assert.Equal("Failed", (string?)testResult.Attribute("outcome"));
            var runIssue = Assert.Single(document.Descendants(ns + "RunInfo"));
            Assert.Equal("Error", (string?)runIssue.Attribute("outcome"));
            Assert.Contains("Assembly cleanup failed", runIssue.Element(ns + "Text")!.Value);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-003")]
    public void Separates_assembly_cleanup_failure_from_duplicate_test_result()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-trx-{Guid.NewGuid():N}");
        try
        {
            var logger = new GovernanceTrxLogger();
            logger.Initialize(new LoggerEvents(), directory);
            var testFailure = Result();
            testFailure.Outcome = TestOutcome.Failed;
            testFailure.ErrorMessage = "Assertion failed.";
            logger.Record(testFailure);

            var cleanupFailure = Result();
            cleanupFailure.Outcome = TestOutcome.Failed;
            cleanupFailure.ErrorMessage = "Assembly Cleanup method failed. Error Message: fixture details.";
            cleanupFailure.ErrorStackTrace = "Assembly_cleanup_fails()";
            logger.Record(cleanupFailure);
            logger.Write();

            var file = Assert.Single(Directory.GetFiles(directory, "governance-*.trx"));
            XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
            var document = XDocument.Load(file);
            var testResult = Assert.Single(document.Descendants(ns + "UnitTestResult"));
            Assert.Equal("Failed", (string?)testResult.Attribute("outcome"));
            var runIssue = Assert.Single(document.Descendants(ns + "RunInfo"));
            Assert.Equal("Failed", (string?)runIssue.Attribute("outcome"));
            Assert.Equal("assembly-cleanup", (string?)runIssue.Attribute("kind"));
            Assert.Contains("Assembly Cleanup method", runIssue.Element(ns + "Text")!.Value);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-01")]
    [Trait("Requirement", "FEAT-01-003")]
    public void Does_not_classify_a_first_failed_test_as_assembly_cleanup_from_its_message_alone()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"governance-trx-{Guid.NewGuid():N}");
        try
        {
            var logger = new GovernanceTrxLogger();
            logger.Initialize(new LoggerEvents(), directory);
            var failed = Result();
            failed.Outcome = TestOutcome.Failed;
            failed.ErrorMessage = "Assembly Cleanup method appears in this ordinary test assertion.";
            logger.Record(failed);
            logger.Write();

            var file = Assert.Single(Directory.GetFiles(directory, "governance-*.trx"));
            XNamespace ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
            var document = XDocument.Load(file);
            Assert.Equal("Failed", (string?)Assert.Single(document.Descendants(ns + "UnitTestResult"))
                .Attribute("outcome"));
            Assert.Empty(document.Descendants(ns + "RunInfo"));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-003")]
    public void Rejects_aggregate_size_and_never_retains_test_result_objects()
    {
        var logger = new GovernanceTrxLogger();
        var result = Result();
        result.TestCase.DisplayName = new string('n', GovernanceTrxLogger.MaximumFieldLength);
        result.Messages.Add(new TestResultMessage("StdOut", new string('o', 100_000)));
        for (var index = 0; index < GovernanceTrxLogger.MaximumResults; index++)
        {
            try
            {
                logger.Record(result);
            }
            catch (InvalidDataException error)
            {
                Assert.StartsWith("MG-GOV-TRX-0004:", error.Message);
                Assert.DoesNotContain(typeof(TestResult), typeof(GovernanceTrxLogger)
                    .GetFields(System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance)
                    .SelectMany(field => new[] { field.FieldType }
                        .Concat(field.FieldType.GetGenericArguments())));
                return;
            }
        }
        throw new Xunit.Sdk.XunitException("The retained-metadata size limit was not enforced.");
    }

    private static TestResult Result(bool includeFeature = true)
    {
        var test = new TestCase("Governance.Case", new Uri("executor://governance/tests"), "tests.dll")
        {
            DisplayName = "Governance.Case"
        };
        if (includeFeature)
        {
            test.Traits.Add(new Trait("Feature", "FEAT-03"));
        }
        return new TestResult(test) { Outcome = TestOutcome.Passed };
    }
}
