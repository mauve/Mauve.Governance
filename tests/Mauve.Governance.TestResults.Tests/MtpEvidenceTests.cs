using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using Mauve.Governance.TestResults;
using Mauve.Governance.Tool;
using Mauve.Governance.Traceability;

namespace Mauve.Governance.TestResults.Tests;

public sealed class MtpEvidenceTests
{
    private static readonly string Root = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "../../../../.."));
    private static readonly string Configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
    private static readonly string Fixture = Path.Combine(Root, "tests", "Mauve.Governance.MtpFixture");

    [Xunit.Fact]
    [Trait("Requirement", "FEAT-01/FEAT-01-001")]
    public async Task Managed_mtp_trx_is_imported_with_runner_metadata()
    {
        using var directory = new TestDirectory();
        var trx = await RunManaged(directory.Path);
        var report = Import(trx, directory.Path);
        AssertRun(Assert.Single(report.Runs));
        var feature = Assert.Single(report.Features);
        Assert.Equal("Passed", feature.Status);
        Assert.Equal(2, feature.Passed);

        var missing = XDocument.Load(trx);
        foreach (var properties in missing.Descendants().Where(element => element.Name.LocalName == "Properties").ToArray())
            properties.Remove();
        var invalid = System.IO.Path.Combine(directory.Path, "missing.trx");
        missing.Save(invalid);
        var output = System.IO.Path.Combine(directory.Path, "invalid.json");
        var result = CliProcessTests.Run("evidence", "test", "import", invalid, "--root", Root,
            "--validation-target", "portable", "--output", output);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Contains("MG-GOV-0002", result.Error);
        Assert.False(File.Exists(output));
    }

    [Fact]
    [Trait("Requirement", "FEAT-01/FEAT-01-001")]
    public async Task Native_aot_mtp_trx_merges_with_managed_evidence()
    {
        using var directory = new TestDirectory();
        var managed = await RunManaged(directory.Path);
        var publish = System.IO.Path.Combine(directory.Path, "publish");
        await Run("dotnet", "publish", System.IO.Path.Combine(Fixture, "Mauve.Governance.MtpFixture.csproj"),
            "--no-restore", "-c", Configuration, "-r", "linux-x64", "--self-contained",
            "-o", publish, "-v:q");
        Assert.False(File.Exists(System.IO.Path.Combine(publish, "Mauve.Governance.MtpFixture.dll")));
        var resultDirectory = System.IO.Path.Combine(directory.Path, "native");
        await Run(System.IO.Path.Combine(publish, "Mauve.Governance.MtpFixture"),
            "--report-trx", "--results-directory", resultDirectory);
        var native = Assert.Single(Directory.GetFiles(resultDirectory, "*.trx"));
        var output = System.IO.Path.Combine(directory.Path, "evidence.json");
        var first = CliProcessTests.Run("evidence", "test", "import", managed, "--root", Root,
            "--validation-target", "portable", "--output", output);
        Assert.True(first.ExitCode == 0, first.Error);
        var second = CliProcessTests.Run("evidence", "test", "import", native, "--input", output,
            "--root", Root, "--validation-target", "portable", "--output", output);
        Assert.True(second.ExitCode == 0, second.Error);
        var report = TrxEvidence.LoadReport(output);
        Assert.Equal(2, report.Runs.Length);
        foreach (var run in report.Runs) AssertRun(run);
        Assert.Equal(4, Assert.Single(report.Features).Passed);
    }

    [Xunit.Fact]
    [Trait("Requirement", "FEAT-01/FEAT-01-001")]
    public void Skipped_native_aot_test_remains_a_traceability_gap()
    {
        var sourcePath = System.IO.Path.Combine(Fixture, "../Mauve.Governance.TestResults.Tests/MtpEvidenceTests.cs");
        var source = TraceabilityGenerator.Generate(
            [new TraceabilitySource(sourcePath, File.ReadAllText(sourcePath))], ["Xunit"]);
        var managed = Assert.Single(source.Tests, test => test.Id.Contains(nameof(Managed_mtp_trx_is_imported_with_runner_metadata), StringComparison.Ordinal));
        var native = Assert.Single(source.Tests, test => test.Id.Contains(nameof(Native_aot_mtp_trx_merges_with_managed_evidence), StringComparison.Ordinal));

        static MatchedTestObservation Observation(TraceabilityTest test, string outcome) =>
            new(new TestObservation(test.Id, test.Id, "FEAT-01", ["FEAT-01-001"], outcome)
            {
                RunnerFullyQualifiedName = test.Id[..test.Id.IndexOf('(')],
                ValidationTargets = []
            }, "run");

        var result = TestCompletenessEvaluator.Evaluate([managed, native], "FEAT-01-001", "portable",
            [Observation(managed, "Passed"), Observation(native, "Skipped")]);

        Assert.Equal("Partial", result.Completeness);
        Assert.Contains(result.MissingTests, id => id.StartsWith(native.Id, StringComparison.Ordinal));
    }

    private static async Task<string> RunManaged(string directory)
    {
        var results = System.IO.Path.Combine(directory, "managed");
        var assembly = System.IO.Path.Combine(Fixture, "bin", Configuration, "net11.0",
            "Mauve.Governance.MtpFixture.dll");
        await Run("dotnet", assembly, "--report-trx", "--results-directory", results);
        return Assert.Single(Directory.GetFiles(results, "*.trx"));
    }

    private static EvidenceReport Import(string trx, string directory)
    {
        var output = System.IO.Path.Combine(directory, "evidence.json");
        var result = CliProcessTests.Run("evidence", "test", "import", trx, "--root", Root,
            "--validation-target", "portable", "--output", output);
        Assert.True(result.ExitCode == 0, result.Error);
        return TrxEvidence.LoadReport(output);
    }

    private static void AssertRun(ImportedRun run)
    {
        Assert.Equal("portable", run.ValidationTarget);
        Assert.Equal(2, run.Tests.Length);
        Assert.All(run.Tests, test =>
        {
            Assert.Equal("Passed", test.Outcome);
            Assert.Equal("FEAT-Payments", test.Feature);
            Assert.Equal("Mauve.Governance.Testing.MSTest.Tests.MetadataTests", test.RunnerFullyQualifiedName);
            Assert.Equal("Mauve.Governance.MtpFixture", test.RunnerAssemblyName);
            Assert.StartsWith("executor://MSTest.Sdk/", test.RunnerExecutorUri);
        });
        var combined = Assert.Single(run.Tests, test => test.Name == "NativeMetadataIsDiscoverable");
        Assert.Equal(["FEAT-Payments-01", "FEAT-Payments-04"], combined.Requirements);
        Assert.Equal(["portable"], Assert.IsType<string[]>(combined.ValidationTargets));
        var parameterized = Assert.Single(run.Tests, test => test.Name.StartsWith("ParameterizedMetadataIsDiscoverable"));
        Assert.Equal(["FEAT-Payments-02"], parameterized.Requirements);
    }

    private static async Task Run(string executable, params string[] arguments)
    {
        var start = new ProcessStartInfo(executable)
        {
            WorkingDirectory = Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        start.Environment["TESTINGPLATFORM_TELEMETRY_OPTOUT"] = "1";
        // Reused MSBuild nodes can keep redirected output pipes open after publish exits.
        if (executable == "dotnet" && arguments.Length > 0 && arguments[0] == "publish")
            start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"Could not start {executable}.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{executable} did not exit within three minutes.");
        }
        Assert.True(process.ExitCode == 0, $"{executable} failed:\n{await stdout}\n{await stderr}");
    }

    private sealed class TestDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "governance-mtp-" + Guid.NewGuid().ToString("N"));

        public TestDirectory() => Directory.CreateDirectory(Path);

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }

    // Keep the Fact name visible to the syntax-only traceability scanner.
    private sealed class FactAttribute : Xunit.FactAttribute
    {
        public FactAttribute()
        {
            if (Environment.GetEnvironmentVariable("GOVERNANCE_TEST_NATIVE_AOT") != "1" ||
                RuntimeInformation.RuntimeIdentifier != "linux-x64")
                Skip = "Set GOVERNANCE_TEST_NATIVE_AOT=1 on linux-x64 with the NativeAOT toolchain.";
        }
    }
}
