using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Mauve.Governance.Testing.Analyzers;
using Xunit;

namespace Mauve.Governance.Testing.Analyzers.Tests;

public sealed class CombinedMetadataTests
{
    private const string ActivePath = "/repo/docs/Requirements/FEAT-A-Example.md";
    private const string PlannedPath = "/repo/docs/Requirements/Planned/FEAT-B-Example.md";
    private const string Active = """
        # FEAT-A: Example
        ## Requirements
        ### FEAT-A-001 - First title
        ### FEAT-A-002 - Second title
        ```
        ### FEAT-A-999 - Not a requirement
        ```
        <div>
        ### FEAT-A-998 - Not a requirement
        </div>
        """;
    private const string Planned = """
        # FEAT-B: Example
        ## Requirements
        ### FEAT-B-001 - Planned title
        """;

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Theory]
    [InlineData("Microsoft.VisualStudio.TestTools.UnitTesting", "TestMethod", "TestProperty")]
    [InlineData("Xunit", "Fact", "Trait")]
    [InlineData("NUnit.Framework", "Test", "Property")]
    public async Task Fix_combines_multiple_native_requirements_and_keeps_feature_only_coverage(
        string ns, string test, string property)
    {
        var source = $$"""
            using {{ns}};
            class Tests {
                [{{test}}]
                [{{property}}("Feature", "FEAT-A")]
                [{{property}}("Feature", "FEAT-B")]
                [{{property}}("Requirement", "FEAT-A-001")]
                [{{property}}("Requirement", "FEAT-A-002")]
                void Test() {}
            }
            """;
        using var fixture = Create(source, (ActivePath, Active), (PlannedPath, Planned));
        var diagnostics = await Analyze(fixture.Document, fixture.Files);
        Assert.Equal(TestMetadataAnalyzer.PreferCombinedMetadataId, Assert.Single(diagnostics).Id);
        var fixedDocument = await Fix(fixture.Document, diagnostics.Single());
        var result = (await fixedDocument.GetTextAsync()).ToString();
        Assert.DoesNotContain($"[{property}(\"Feature\", \"FEAT-A\")]", result);
        Assert.Contains($"[{property}(\"Feature\", \"FEAT-B\")]", result);
        Assert.Contains("FEAT-A/FEAT-A-001 First title", result);
        Assert.Contains("FEAT-A/FEAT-A-002 Second title", result);
        Assert.Empty(await Analyze(fixedDocument, fixture.Files));
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Theory]
    [InlineData("Xunit", "Fact", "XunitV2")]
    [InlineData("Xunit", "Fact", "XunitV3")]
    [InlineData("NUnit.Framework", "Test", "NUnit")]
    public async Task Fix_uses_existing_wrapper_overload(string ns, string test, string adapter)
    {
        var source = $$"""
            using {{ns}};
            using Mauve.Governance.Testing.{{adapter}};
            class Tests {
                [{{test}}]
                [Feature("FEAT-A")]
                [Requirement("FEAT-A-001")]
                [Requirement("FEAT-A-002")]
                void Test() {}
            }
            """;
        using var fixture = Create(source, (ActivePath, Active));
        var diagnostic = Assert.Single(await Analyze(fixture.Document, fixture.Files));
        var fixedDocument = await Fix(fixture.Document, diagnostic);
        var result = (await fixedDocument.GetTextAsync()).ToString();
        Assert.DoesNotContain("[Feature(", result);
        Assert.Contains("[Requirement(\"FEAT-A\", \"FEAT-A-001 First title\")]", result);
        Assert.Contains("[Requirement(\"FEAT-A\", \"FEAT-A-002 Second title\")]", result);
        Assert.Empty(await Analyze(fixedDocument, fixture.Files));
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Fact]
    public async Task Inventory_distinguishes_active_planned_unknown_and_fenced_headings()
    {
        const string source = """
            using Xunit;
            class Tests {
                [Fact] [Trait("Requirement", "FEAT-A/FEAT-A-001 Title")] void Active() {}
                [Fact] [Trait("Requirement", "FEAT-B/FEAT-B-001")] void Planned() {}
                [Fact] [Trait("Requirement", "FEAT-A/FEAT-A-999")] void Unknown() {}
            }
            """;
        using var fixture = Create(source, (ActivePath, Active), (PlannedPath, Planned));
        var diagnostic = Assert.Single(await Analyze(fixture.Document, fixture.Files));
        Assert.Equal(TestMetadataAnalyzer.UnknownRequirementId, diagnostic.Id);
        Assert.Contains("FEAT-A-999", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Theory]
    [InlineData("  ")]
    [InlineData("    ")]
    public async Task Inventory_accepts_whitespace_before_requirement_ids(string spacing)
    {
        using var fixture = Create("""
            using Xunit;
            class Tests {
                [Fact] [Trait("Feature", "FEAT-A")]
                [Trait("Requirement", "FEAT-A-001")] void Test() {}
            }
            """, (ActivePath, $"# FEAT-A: Example\n## Requirements\n###{spacing}FEAT-A-001 - First title\n"));
        var diagnostic = Assert.Single(await Analyze(fixture.Document, fixture.Files));
        Assert.Equal(TestMetadataAnalyzer.PreferCombinedMetadataId, diagnostic.Id);
        var fixedDocument = await Fix(fixture.Document, diagnostic);
        Assert.Contains("FEAT-A/FEAT-A-001 First title", (await fixedDocument.GetTextAsync()).ToString());
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Theory]
    [InlineData(128, false)]
    [InlineData(129, true)]
    public async Task Inventory_validates_feature_id_suffix_length(int suffixLength, bool invalid)
    {
        var feature = "FEAT-" + new string('A', suffixLength);
        var id = feature + "-001";
        using var fixture = Create($$"""
            using Xunit;
            class Tests {
                [Fact] [Trait("Requirement", "{{feature}}/{{id}}")] void Test() {}
            }
            """, ($"/repo/docs/Requirements/{feature}-Example.md", $"# {feature}: Example\n### {id} - Title\n"));
        var diagnostics = await Analyze(fixture.Document, fixture.Files);
        if (invalid)
        {
            Assert.Equal(TestMetadataAnalyzer.InvalidRequirementInventoryId, Assert.Single(diagnostics).Id);
        }
        else
        {
            Assert.Empty(diagnostics);
        }
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Theory]
    [InlineData(128, false, false)]
    [InlineData(129, false, true)]
    [InlineData(128, true, false)]
    [InlineData(129, true, true)]
    public async Task Inventory_validates_requirement_id_suffix_length(int suffixLength, bool planned, bool invalid)
    {
        var id = "FEAT-A-" + new string('A', suffixLength);
        var path = planned ? "/repo/docs/Requirements/Planned/FEAT-A-Example.md" : ActivePath;
        using var fixture = Create($$"""
            using Xunit;
            class Tests {
                [Fact] [Trait("Requirement", "FEAT-A/{{id}}")] void Test() {}
            }
            """, (path, $"# FEAT-A: Example\n### {id} - Title\n"));
        var diagnostics = await Analyze(fixture.Document, fixture.Files);
        if (invalid)
        {
            Assert.Equal(TestMetadataAnalyzer.InvalidRequirementInventoryId, Assert.Single(diagnostics).Id);
        }
        else
        {
            Assert.Empty(diagnostics);
        }
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Fact]
    public async Task Invalid_inventory_is_reported_instead_of_claiming_requirements_are_unknown()
    {
        using var fixture = Create("""
            using Xunit;
            class Tests { [Fact] [Trait("Requirement", "FEAT-A/FEAT-A-001")] void Test() {} }
            """, (ActivePath, "not a feature document"));
        var diagnostic = Assert.Single(await Analyze(fixture.Document, fixture.Files));
        Assert.Equal(TestMetadataAnalyzer.InvalidRequirementInventoryId, diagnostic.Id);
    }

    [Trait("Requirement", "FEAT-03/FEAT-03-001")]
    [Theory]
    [InlineData("# FEAT-A: Example\n### FEAT-A-001 - One\n### FEAT-A-001 - Duplicate")]
    [InlineData("# FEAT-A: Example\n### FEAT-B-001 - Wrong feature")]
    [InlineData("# FEAT-A: Example\n### FEAT-A-! - Invalid")]
    public async Task Invalid_document_declarations_fail_the_inventory(string document)
    {
        using var fixture = Create("""
            using Xunit;
            class Tests { [Fact] [Trait("Requirement", "FEAT-A/FEAT-A-001")] void Test() {} }
            """, (ActivePath, document));
        Assert.Equal(TestMetadataAnalyzer.InvalidRequirementInventoryId,
            Assert.Single(await Analyze(fixture.Document, fixture.Files)).Id);
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Fact]
    public async Task Unknown_legacy_requirement_is_reported_even_when_its_feature_is_missing()
    {
        using var fixture = Create("""
            using Xunit;
            class Tests {
                [Fact] [Trait("Requirement", "FEAT-A-999")] void Test() {}
            }
            """, (ActivePath, Active));
        var diagnostics = await Analyze(fixture.Document, fixture.Files);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == TestMetadataAnalyzer.MissingFeatureId);
        Assert.Contains(diagnostics, diagnostic => diagnostic.Id == TestMetadataAnalyzer.UnknownRequirementId);
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Fact]
    public async Task Unknown_title_falls_back_to_id_and_combined_duplicate_is_diagnosed()
    {
        using var fixture = Create("""
            using Xunit;
            class Tests {
                [Fact] [Trait("Feature", "FEAT-A")]
                [Trait("Requirement", "FEAT-A-001")] void Test() {}
            }
            """);
        var diagnostic = Assert.Single(await Analyze(fixture.Document, fixture.Files));
        var fixedDocument = await Fix(fixture.Document, diagnostic);
        Assert.Contains("FEAT-A/FEAT-A-001\"", (await fixedDocument.GetTextAsync()).ToString());

        using var duplicate = Create("""
            using Xunit;
            class Tests {
                [Fact] [Trait("Requirement", "FEAT-A/FEAT-A-001 One")]
                [Trait("Requirement", "FEAT-A|FEAT-A-001 Another")] void Test() {}
            }
            """);
        Assert.Contains(await Analyze(duplicate.Document, duplicate.Files),
            diagnostic => diagnostic.Id == TestMetadataAnalyzer.ConflictingMetadataId);
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Theory]
    [InlineData(121, false, true)]
    [InlineData(122, false, false)]
    [InlineData(121, true, true)]
    [InlineData(122, true, false)]
    public async Task Fix_is_offered_only_when_requirement_id_fits_combined_format(
        int suffixLength, bool wrapper, bool expectFix)
    {
        var id = "FEAT-A-" + new string('A', suffixLength);
        var feature = wrapper ? "[Feature(\"FEAT-A\")]" : "[Trait(\"Feature\", \"FEAT-A\")]";
        var requirement = wrapper ? $"[Requirement(\"{id}\")]" : $"[Trait(\"Requirement\", \"{id}\")]";
        using var fixture = Create($$"""
            using Xunit;
            using Mauve.Governance.Testing.XunitV2;
            class Tests {
                [Fact] {{feature}} {{requirement}} void Test() {}
            }
            """);
        var diagnostic = Assert.Single(await Analyze(fixture.Document, fixture.Files));
        var actions = new List<CodeAction>();
        await new CombineMetadataCodeFixProvider().RegisterCodeFixesAsync(
            new CodeFixContext(fixture.Document, diagnostic, (action, _) => actions.Add(action), CancellationToken.None));
        Assert.Equal(expectFix, actions.Count == 1);
        if (expectFix)
        {
            var updated = await Fix(fixture.Document, diagnostic);
            Assert.Empty(await Analyze(updated, fixture.Files));
        }
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Theory]
    [InlineData(4078, false, true)]
    [InlineData(4079, false, false)]
    [InlineData(4078, true, true)]
    [InlineData(4079, true, false)]
    public async Task Fix_uses_inventory_title_only_when_combined_metadata_fits_trx_limit(
        int titleLength, bool wrapper, bool expectTitle)
    {
        var title = new string('T', titleLength);
        var feature = wrapper ? "[Feature(\"FEAT-A\")]" : "[Trait(\"Feature\", \"FEAT-A\")]";
        var requirement = wrapper ? "[Requirement(\"FEAT-A-001\")]" : "[Trait(\"Requirement\", \"FEAT-A-001\")]";
        using var fixture = Create($$"""
            using Xunit;
            using Mauve.Governance.Testing.XunitV2;
            class Tests {
                [Fact] {{feature}} {{requirement}} void Test() {}
            }
            """, (ActivePath, $"# FEAT-A: Example\n## Requirements\n### FEAT-A-001 - {title}\n"));
        var diagnostic = Assert.Single(await Analyze(fixture.Document, fixture.Files));
        var updated = await Fix(fixture.Document, diagnostic);
        var text = (await updated.GetTextAsync()).ToString();
        Assert.Equal(expectTitle, text.Contains(title, StringComparison.Ordinal));
        Assert.Contains("FEAT-A-001", text);
        Assert.Empty(await Analyze(updated, fixture.Files));
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Fact]
    public async Task Fix_all_updates_each_method_without_touching_already_combined_links()
    {
        using var fixture = Create("""
            using Xunit;
            class Tests {
                [Fact, Trait("Feature", "FEAT-A"), Trait("Requirement", "FEAT-A-001")]
                [Trait("Requirement", "FEAT-B/FEAT-B-001 Existing title")]
                void First() {}
                [Fact]
                [Trait("Feature", "FEAT-A")] // preserve this comment
                [Trait("Requirement", "FEAT-A-002")]
                void Second() {}
                [Fact] [Trait("Feature", "FEAT-B")]
                [Trait("Requirement", "FEAT-B-001")]
                void Third() {}
            }
            """, (ActivePath, Active), (PlannedPath, Planned));
        var diagnostics = await Analyze(fixture.Document, fixture.Files);
        Assert.Equal(3, diagnostics.Length);
        var provider = new CombineMetadataCodeFixProvider();
        var context = new FixAllContext(fixture.Document, provider, FixAllScope.Document, "CombineMetadata",
            provider.FixableDiagnosticIds, new FixAllDiagnostics(diagnostics), CancellationToken.None);
        var action = await provider.GetFixAllProvider().GetFixAsync(context);
        Assert.NotNull(action);
        var operations = await action.GetOperationsAsync(CancellationToken.None);
        var updated = Assert.Single(operations.OfType<ApplyChangesOperation>()).ChangedSolution
            .GetDocument(fixture.Document.Id)!;
        var text = (await updated.GetTextAsync()).ToString();
        Assert.Contains("FEAT-A/FEAT-A-001 First title", text);
        Assert.Contains("FEAT-A/FEAT-A-002 Second title", text);
        Assert.Contains("FEAT-B/FEAT-B-001 Existing title", text);
        Assert.Contains("FEAT-B/FEAT-B-001 Planned title", text);
        Assert.Contains("// preserve this comment", text);
        Assert.Empty(await Analyze(updated, fixture.Files));
    }

    [Trait("Feature", "FEAT-03")]
    [Trait("Requirement", "FEAT-03-001")]
    [Fact]
    public async Task Fix_all_skips_unsafe_requirement_arguments_and_fixes_safe_methods()
    {
        using var fixture = Create("""
            using Xunit;
            using Mauve.Governance.Testing.XunitV2;
            class OptionalTraitAttribute : TraitAttribute {
                public OptionalTraitAttribute(string name, string value = "FEAT-A-001") : base(name, value) {}
            }
            class Tests {
                [Fact] [Trait("Feature", "FEAT-A")]
                [Trait("Requirement", "FEAT-A-" /* native comment */ + "001")]
                void NativeComment() {}
                [Fact] [Feature("FEAT-A")]
                [Requirement("FEAT-A-" /* wrapper comment */ + "001")]
                void WrapperComment() {}
                [Fact] [Trait("Feature", "FEAT-A")]
                [OptionalTrait("Requirement")]
                void OptionalArgument() {}
                [Fact] [/* feature list comment */ Trait("Feature", "FEAT-A")]
                [Trait("Requirement", "FEAT-A-001")]
                void FeatureListComment() {}
                [Fact, Trait("Feature", "FEAT-A"), /* separator comment */ Trait("Requirement", "FEAT-A-001")]
                void SeparatorComment() {}
                [Fact] [Trait("Feature", "FEAT-A")]
                [Trait("Requirement", "FEAT-A-001")]
                void Safe() {}
            }
            """, (ActivePath, Active));
        var diagnostics = await Analyze(fixture.Document, fixture.Files);
        Assert.Equal(6, diagnostics.Length);
        var provider = new CombineMetadataCodeFixProvider();
        foreach (var diagnostic in diagnostics.Where(diagnostic => !diagnostic.GetMessage().Contains("'Safe'", StringComparison.Ordinal)))
        {
            var actions = new List<CodeAction>();
            await provider.RegisterCodeFixesAsync(new CodeFixContext(fixture.Document, diagnostic,
                (action, _) => actions.Add(action), CancellationToken.None));
            Assert.Empty(actions);
        }

        var context = new FixAllContext(fixture.Document, provider, FixAllScope.Document, "CombineMetadata",
            provider.FixableDiagnosticIds, new FixAllDiagnostics(diagnostics), CancellationToken.None);
        var action = await provider.GetFixAllProvider().GetFixAsync(context);
        Assert.NotNull(action);
        var operations = await action.GetOperationsAsync(CancellationToken.None);
        var updated = Assert.Single(operations.OfType<ApplyChangesOperation>()).ChangedSolution
            .GetDocument(fixture.Document.Id)!;
        var text = (await updated.GetTextAsync()).ToString();
        Assert.Contains("/* native comment */", text);
        Assert.Contains("/* wrapper comment */", text);
        Assert.Contains("/* feature list comment */", text);
        Assert.Contains("/* separator comment */", text);
        Assert.Contains("[OptionalTrait(\"Requirement\")]", text);
        Assert.Contains("FEAT-A/FEAT-A-001 First title", text);
        Assert.Equal(5, (await Analyze(updated, fixture.Files)).Length);
    }

    private static Fixture Create(string source, params (string Path, string Content)[] files)
    {
        var workspace = new AdhocWorkspace();
        var project = workspace.AddProject("Fixture", LanguageNames.CSharp)
            .WithCompilationOptions(new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);
        project = project.AddMetadataReferences(platform.Select(path => MetadataReference.CreateFromFile(path)));
        project = project.AddDocument("frameworks.cs", TestMetadataAnalyzerTests.Frameworks).Project;
        var document = project.AddDocument("test.cs", source);
        var solution = document.Project.Solution;
        foreach (var (path, content) in files)
        {
            solution = solution.AddAdditionalDocument(DocumentId.CreateNewId(document.Project.Id),
                Path.GetFileName(path), SourceText.From(content), filePath: path);
        }
        workspace.TryApplyChanges(solution);
        return new Fixture(workspace, workspace.CurrentSolution.GetDocument(document.Id)!, files);
    }

    private static async Task<ImmutableArray<Diagnostic>> Analyze(Document document, (string Path, string Content)[] files)
    {
        var compilation = (await document.Project.GetCompilationAsync())!;
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
        var additional = files.Select(file => (AdditionalText)new FixtureText(file.Path, file.Content)).ToImmutableArray();
        return await compilation.WithAnalyzers([new TestMetadataAnalyzer()], new AnalyzerOptions(additional))
            .GetAnalyzerDiagnosticsAsync();
    }

    private static async Task<Document> Fix(Document document, Diagnostic diagnostic)
    {
        var actions = new List<CodeAction>();
        var provider = new CombineMetadataCodeFixProvider();
        await provider.RegisterCodeFixesAsync(new CodeFixContext(document, diagnostic,
            (action, _) => actions.Add(action), CancellationToken.None));
        var operations = await Assert.Single(actions).GetOperationsAsync(CancellationToken.None);
        var applied = Assert.Single(operations.OfType<ApplyChangesOperation>());
        return applied.ChangedSolution.GetDocument(document.Id)!;
    }

    private sealed record Fixture(AdhocWorkspace Workspace, Document Document, (string Path, string Content)[] Files) : IDisposable
    {
        public void Dispose() => Workspace.Dispose();
    }

    private sealed class FixtureText(string path, string content) : AdditionalText
    {
        public override string Path { get; } = path;
        public override SourceText GetText(CancellationToken cancellationToken = default) =>
            SourceText.From(content, Encoding.UTF8);
    }

    private sealed class FixAllDiagnostics(ImmutableArray<Diagnostic> diagnostics) : FixAllContext.DiagnosticProvider
    {
        public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(
            Document document, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(
            Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>([]);

        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(
            Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);
    }
}
