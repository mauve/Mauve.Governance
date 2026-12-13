using System.Text.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Mauve.Governance.Metadata;

namespace Mauve.Governance.Traceability;

public sealed record TraceabilitySource(string Path, string Text);
public sealed record TraceabilityParseOptions(string? LanguageVersion = null, IReadOnlyList<string>? PreprocessorSymbols = null);
public sealed record TraceabilityDiagnostic(string Code, string Path, int Line, string Message);
public sealed record TraceabilityCase(string Id, string Kind, string Attribute, IReadOnlyList<string> Arguments);
public sealed record TraceabilityRequirementLink(string Feature, string Requirement);
public sealed record TraceabilityTest(
    string Id, string Framework, string Path,
    [property: System.Text.Json.Serialization.JsonIgnore] int Line, string? Feature,
    IReadOnlyList<string> Requirements, IReadOnlyList<TraceabilityCase> Cases)
{
    public IReadOnlyList<string> ValidationTargets { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Features { get; init; } = Array.Empty<string>();
    public IReadOnlyList<TraceabilityRequirementLink> RequirementLinks { get; init; } =
        Array.Empty<TraceabilityRequirementLink>();
}
public sealed record TraceabilityRequirement(string Id, IReadOnlyList<string> Tests, int Cases);
public sealed record TraceabilityFeature(
    string Id, IReadOnlyList<string> Tests, int Cases, IReadOnlyList<TraceabilityRequirement> Requirements);

/// <summary>A static source index, not evidence that any test was discovered or executed by a runner.</summary>
public sealed record TraceabilityReport(
    int SchemaVersion, string EvidenceDisclaimer, IReadOnlyList<TraceabilityTest> Tests,
    IReadOnlyList<TraceabilityFeature> Features, IReadOnlyList<TraceabilityDiagnostic> Diagnostics)
{
    public bool IsValid => Diagnostics.Count == 0;

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    }) + "\n";
}

/// <summary>
/// Reads C# source syntax only. Attribute types and constants are recognized lexically; no
/// compilation, reflection, assembly loading, runner discovery or runtime data enumeration occurs.
/// </summary>
public static class TraceabilityGenerator
{
    public const int MaximumSourceFileBytes = 1024 * 1024;
    public const int MaximumTotalSourceBytes = 32 * 1024 * 1024;
    public const int MaximumSourceFiles = 4096;
    public const int MaximumDirectoryDepth = 32;
    public const int MaximumProjectFileBytes = 128 * 1024;
    public const int MaximumProjectFiles = 512;

    private const string Disclaimer =
        "Source-only annotation index; not test discovery, execution evidence, coverage, or a TRX report. " +
        "Case counts represent source case descriptors, not executed invocations; dynamic data " +
        "sources, custom-derived attributes and non-literal metadata cannot be evaluated without compilation or running code.";

    private static readonly StringComparer Order = StringComparer.Ordinal;

    /// <summary>Generate a report from explicitly supplied paths and source text; paths must be unique.</summary>
    public static TraceabilityReport Generate(
        IEnumerable<TraceabilitySource> sources, IEnumerable<string>? implicitUsings = null,
        TraceabilityParseOptions? parseOptions = null)
        => GenerateCore(sources, implicitUsings, new Dictionary<string, string[]>(Order),
            new Dictionary<string, string>(Order), new Dictionary<string, CSharpParseOptions>(Order), parseOptions);

    private static TraceabilityReport GenerateCore(
        IEnumerable<TraceabilitySource> sources, IEnumerable<string>? implicitUsings,
        IReadOnlyDictionary<string, string[]> projectUsings, IReadOnlyDictionary<string, string> projectScopes,
        IReadOnlyDictionary<string, CSharpParseOptions> projectParseOptions, TraceabilityParseOptions? parseConfiguration)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var files = sources.OrderBy(s => s.Path, Order).ToArray();
        var tests = new List<TraceabilityTest>();
        var diagnostics = new List<TraceabilityDiagnostic>();
        var paths = new HashSet<string>(Order);
        var fallbackParseOptions = CreateParseOptions(parseConfiguration, new([], null, [], null));
        var globalImports = files.GroupBy(s => projectScopes.GetValueOrDefault(s.Path) ?? "", Order)
            .ToDictionary(g => g.Key,
                g => g.SelectMany(s => CSharpSyntaxTree.ParseText(s.Text,
                        projectParseOptions.GetValueOrDefault(s.Path) ?? fallbackParseOptions).GetCompilationUnitRoot()
                    .Usings.Where(u => u.GlobalKeyword != default)).ToArray(), Order);
        var injectedImports = (implicitUsings ?? Array.Empty<string>()).ToArray();
        foreach (var source in files)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(source.Path);
            ArgumentNullException.ThrowIfNull(source.Text);
            if (!paths.Add(source.Path))
            {
                diagnostics.Add(new("TRACE008", source.Path, 0, "Duplicate source path."));
                continue;
            }

            var tree = CSharpSyntaxTree.ParseText(source.Text,
                projectParseOptions.GetValueOrDefault(source.Path) ?? fallbackParseOptions, source.Path);
            var root = tree.GetCompilationUnitRoot();
            var sourceImports = injectedImports
                .Concat(projectUsings.GetValueOrDefault(source.Path) ?? [])
                .ToArray();
            foreach (var error in tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error))
            {
                diagnostics.Add(new("TRACE001", source.Path, error.Location.GetLineSpan().StartLinePosition.Line + 1,
                    "C# source syntax error: " + error.GetMessage()));
            }

            foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                var imports = root.Usings.Concat(method.Ancestors()
                    .OfType<BaseNamespaceDeclarationSyntax>().Reverse()
                    .SelectMany(n => n.Usings))
                    .Concat(globalImports[projectScopes.GetValueOrDefault(source.Path) ?? ""]).ToArray();
                ProcessMethod(method, imports, sourceImports, source.Path, tests, diagnostics);
            }
        }

        foreach (var group in tests.GroupBy(t => t.Id, Order).Where(g => g.Count() > 1))
        {
            foreach (var test in group)
            {
                diagnostics.Add(new("TRACE007", test.Path, test.Line, $"Duplicate test identity '{test.Id}'."));
            }
        }

        var sortedTests = tests.OrderBy(t => t.Id, Order).ThenBy(t => t.Path, Order)
            .ThenBy(t => t.Line).ToArray();
        var features = sortedTests.SelectMany(test => TestFeatures(test).Select(feature => (Feature: feature, Test: test)))
            .GroupBy(item => item.Feature, Order)
            .OrderBy(group => group.Key, Order)
            .Select(group => new TraceabilityFeature(group.Key,
                group.Select(item => item.Test.Id).Distinct(Order).ToArray(),
                group.Sum(item => item.Test.Cases.Count),
                group.SelectMany(item => TestLinks(item.Test)
                        .Where(link => link.Feature == group.Key)
                        .Select(link => (Requirement: link.Requirement, Test: item.Test)))
                    .GroupBy(item => item.Requirement, Order).OrderBy(requirement => requirement.Key, Order)
                    .Select(requirement => new TraceabilityRequirement(requirement.Key,
                        requirement.Select(item => item.Test.Id).Distinct(Order).OrderBy(id => id, Order).ToArray(),
                        requirement.Sum(item => item.Test.Cases.Count))).ToArray()))
            .ToArray();
        return new(2, Disclaimer, sortedTests, features,
            diagnostics.OrderBy(d => d.Path, Order).ThenBy(d => d.Line).ThenBy(d => d.Code, Order)
                .ThenBy(d => d.Message, Order).ToArray());
    }

    /// <summary>
    /// Read only .cs files below a directory, excluding build outputs and version-control directories.
    /// Exceeding any byte, file-count or traversal-depth limit throws InvalidDataException.
    /// </summary>
    public static TraceabilityReport GenerateFromDirectory(
        string directory, IEnumerable<string>? implicitUsings = null,
        TraceabilityParseOptions? parseConfiguration = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        var root = Path.GetFullPath(directory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException(root);
        }

        var files = new List<TraceabilitySource>();
        var projectUsings = new Dictionary<string, string[]>(Order);
        var projectScopes = new Dictionary<string, string>(Order);
        var projectParseOptions = new Dictionary<string, CSharpParseOptions>(Order);
        var projectCount = 0;
        long totalBytes = 0;
        Walk(root, 0, [], "");
        return GenerateCore(files, implicitUsings, projectUsings, projectScopes,
            projectParseOptions, parseConfiguration);

        void Walk(string current, int depth, string[] inheritedUsings, string inheritedScope)
        {
            if (depth > MaximumDirectoryDepth)
            {
                throw new InvalidDataException(
                    $"Source directory depth exceeds {MaximumDirectoryDepth}: {Path.GetRelativePath(root, current)}");
            }

            var projectPaths = Directory.EnumerateFiles(current, "*.csproj")
                .Where(p => (File.GetAttributes(p) & FileAttributes.ReparsePoint) == 0)
                .Order(Order).ToArray();
            if (projectPaths.Length > 1)
            {
                throw new InvalidDataException(
                    $"Multiple project files share source directory: {Path.GetRelativePath(root, current)}");
            }

            var scope = inheritedScope;
            var usings = inheritedUsings;
            var parseOptions = CreateParseOptions(parseConfiguration, new([], null, [], null));
            if (projectPaths.Length == 1)
            {
                if (++projectCount > MaximumProjectFiles)
                {
                    throw new InvalidDataException($"Project file count exceeds {MaximumProjectFiles}.");
                }

                scope = Path.GetRelativePath(root, projectPaths[0]).Replace('\\', '/');
                var settings = ReadProjectSettings(root, projectPaths[0]);
                usings = settings.Usings;
                parseOptions = CreateParseOptions(parseConfiguration, settings);
            }

            foreach (var path in Directory.EnumerateFiles(current, "*.cs").Order(Order))
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                if (files.Count >= MaximumSourceFiles)
                {
                    throw new InvalidDataException($"Source file count exceeds {MaximumSourceFiles}.");
                }

                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length > MaximumSourceFileBytes)
                {
                    throw new InvalidDataException(
                        $"Source file exceeds {MaximumSourceFileBytes} bytes: {Path.GetRelativePath(root, path)}");
                }

                if (totalBytes + stream.Length > MaximumTotalSourceBytes)
                {
                    throw new InvalidDataException($"Total source bytes exceed {MaximumTotalSourceBytes}.");
                }

                using var content = new MemoryStream();
                var buffer = new byte[8192];
                int count;
                while ((count = stream.Read(buffer)) != 0)
                {
                    if (content.Length + count > MaximumSourceFileBytes)
                    {
                        throw new InvalidDataException(
                            $"Source file exceeds {MaximumSourceFileBytes} bytes: {Path.GetRelativePath(root, path)}");
                    }

                    if (totalBytes + content.Length + count > MaximumTotalSourceBytes)
                    {
                        throw new InvalidDataException($"Total source bytes exceed {MaximumTotalSourceBytes}.");
                    }

                    content.Write(buffer, 0, count);
                }

                totalBytes += content.Length;
                content.Position = 0;
                using var reader = new StreamReader(content, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
                files.Add(new(relative, reader.ReadToEnd()));
                projectUsings.Add(relative, usings);
                projectScopes.Add(relative, scope);
                projectParseOptions.Add(relative, parseOptions);
            }

            foreach (var child in Directory.EnumerateDirectories(current).Order(Order))
            {
                if (new[] { "bin", "obj", ".git", ".vs", "node_modules" }
                        .Contains(Path.GetFileName(child), Order) ||
                    (File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                Walk(child, depth + 1, usings, scope);
            }
        }
    }

    private sealed record ProjectSettings(string[] Usings, string? LanguageVersion,
        string[] Defines, string? TargetFramework);

    private static ProjectSettings ReadProjectSettings(string root, string projectPath)
    {
        var usings = new List<string>();
        string? languageVersion = null;
        string? targetFramework = null;
        string[] defines = [];
        try
        {
            var document = LoadProjectDocument(projectPath);
            var configurationFiles = new List<string>();
            for (var directory = Path.GetDirectoryName(projectPath); directory != null; directory = Path.GetDirectoryName(directory))
            {
                var props = Path.Combine(directory, "Directory.Build.props");
                var targets = Path.Combine(directory, "Directory.Build.targets");
                if (File.Exists(props)) configurationFiles.Insert(0, props);
                if (File.Exists(targets)) configurationFiles.Add(targets);
                if (string.Equals(directory, root, StringComparison.Ordinal)) break;
            }

            var projectDocuments = new List<XDocument>();
            foreach (var configurationPath in configurationFiles.Distinct(Order))
            {
                projectDocuments.Add(LoadProjectDocument(configurationPath));
            }
            projectDocuments.Add(document);
            foreach (var projectDocument in projectDocuments)
            {
                foreach (var property in projectDocument.Descendants().Where(e =>
                             e.Name.LocalName is "LangVersion" or "DefineConstants" or "TargetFramework" or "TargetFrameworks"))
                {
                    if (property.Attributes().Any(a => a.Name.LocalName == "Condition") ||
                        property.Ancestors().Any(e => e.Attribute("Condition") != null))
                    {
                        throw new InvalidDataException(
                            $"Conditional project parse settings cannot be evaluated safely: {projectPath}");
                    }

                    var value = property.Value.Trim();
                    if (value.Contains("$(", StringComparison.Ordinal))
                    {
                        throw new InvalidDataException(
                            $"Unevaluated project property in parse settings cannot be resolved: {projectPath}");
                    }

                    switch (property.Name.LocalName)
                    {
                        case "LangVersion":
                            languageVersion = value;
                            break;
                        case "DefineConstants":
                            defines = value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                            break;
                        case "TargetFramework":
                            targetFramework = value;
                            break;
                        case "TargetFrameworks":
                            targetFramework = SelectTargetFramework(value.Split(';',
                                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                            break;
                    }
                }
            }

            foreach (var package in projectDocuments.SelectMany(document =>
                         document.Descendants().Where(element =>
                             element.Name.LocalName == "PackageReference")))
            {
                var include = (string?)package.Attribute("Include");
                var update = (string?)package.Attribute("Update");
                var remove = (string?)package.Attribute("Remove");
                var referencesMSTest = new[] { include, update, remove }
                    .Any(value => value is not null &&
                        (value.Equals("MSTest", StringComparison.OrdinalIgnoreCase) ||
                         value.Equals("MSTest.TestFramework", StringComparison.OrdinalIgnoreCase)));
                if (!referencesMSTest)
                {
                    continue;
                }

                if (package.Attributes().Any(attribute => attribute.Name.LocalName == "Condition") ||
                    package.Ancestors().Any(element => element.Attribute("Condition") is not null) ||
                    update is not null || remove is not null)
                {
                    throw new InvalidDataException(
                        $"Conditional or modified MSTest package reference cannot be resolved safely: {projectPath}");
                }

                if (include is not null)
                {
                    usings.Add("Microsoft.VisualStudio.TestTools.UnitTesting");
                }
            }

            foreach (var element in document.Descendants().Where(e => e.Name.LocalName == "Using"))
            {
                if (element.Attributes().Any(a => a.Name.LocalName is "Condition" or "Alias" or "Static" or "Remove" or "Update") ||
                    element.Ancestors().Any(e => e.Attribute("Condition") != null))
                {
                    throw new InvalidDataException($"Conditional or modified project Using cannot be evaluated: {projectPath}");
                }

                var name = (string?)element.Attribute("Include");
                if (name == null || name.Length == 0 ||
                    !name.Split('.').All(segment => segment.Length > 0 &&
                        (char.IsLetter(segment[0]) || segment[0] == '_') &&
                        segment.Skip(1).All(c => char.IsLetterOrDigit(c) || c == '_')))
                {
                    throw new InvalidDataException($"Project Using cannot be resolved as a namespace: {projectPath}");
                }

                usings.Add(name);
            }

            return new(usings.Distinct(Order).ToArray(), languageVersion, defines, targetFramework);
        }
        catch (XmlException exception)
        {
            throw new InvalidDataException($"Invalid project XML: {projectPath}", exception);
        }
    }

    private static XDocument LoadProjectDocument(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumProjectFileBytes)
        {
            throw new InvalidDataException($"Project file exceeds {MaximumProjectFileBytes} bytes: {path}");
        }
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumProjectFileBytes
        });
        return XDocument.Load(reader);
    }

    private static string? SelectTargetFramework(IReadOnlyList<string> frameworks) =>
        frameworks.Count == 0 ? null : frameworks.OrderByDescending(ParseTargetFrameworkVersion).First();

    private static Version ParseTargetFrameworkVersion(string framework)
    {
        var separator = framework.IndexOfAny(['0', '1', '2', '3', '4', '5', '6', '7', '8', '9']);
        return separator >= 0 && Version.TryParse(framework[separator..], out var version)
            ? version
            : new Version(0, 0);
    }

    private static CSharpParseOptions CreateParseOptions(TraceabilityParseOptions? overrides,
        ProjectSettings settings)
    {
        var languageText = overrides?.LanguageVersion ?? settings.LanguageVersion;
        var language = LanguageVersion.Latest;
        if (!string.IsNullOrWhiteSpace(languageText) &&
            (!LanguageVersionFacts.TryParse(languageText, out language) || language == LanguageVersion.Default))
        {
            throw new InvalidDataException($"Unsupported C# language version '{languageText}'.");
        }

        var symbols = new HashSet<string>(settings.Defines, Order);
        foreach (var symbol in FrameworkSymbols(settings.TargetFramework))
        {
            symbols.Add(symbol);
        }
        foreach (var symbol in overrides?.PreprocessorSymbols ?? [])
        {
            if (symbol.Length == 0 || !(char.IsLetter(symbol[0]) || symbol[0] == '_') ||
                symbol.Skip(1).Any(c => !(char.IsLetterOrDigit(c) || c == '_')))
            {
                throw new InvalidDataException($"Invalid preprocessor symbol '{symbol}'.");
            }
            symbols.Add(symbol);
        }
        return CSharpParseOptions.Default.WithLanguageVersion(language).WithPreprocessorSymbols(symbols);
    }

    private static IEnumerable<string> FrameworkSymbols(string? targetFramework)
    {
        if (string.IsNullOrWhiteSpace(targetFramework)) yield break;
        var prefix = targetFramework.StartsWith("netstandard", StringComparison.OrdinalIgnoreCase)
            ? "NETSTANDARD"
            : targetFramework.StartsWith("netcoreapp", StringComparison.OrdinalIgnoreCase)
                ? "NETCOREAPP"
                : "NET";
        var version = targetFramework[(prefix == "NET" ? 3 : prefix.Length)..]
            .Replace('.', '_').Replace('-', '_');
        if (version.Length == 0) yield break;
        yield return prefix + version;
        yield return prefix + version + "_OR_GREATER";
        if (prefix == "NET")
        {
            yield return "NET";
            if (int.TryParse(version.Split('_')[0], out var major) && major >= 5)
            {
                yield return "NETCOREAPP";
                yield return "NETCOREAPP" + version + "_OR_GREATER";
            }
        }
    }

    private static void ProcessMethod(MethodDeclarationSyntax method, UsingDirectiveSyntax[] imports,
        string[] injectedImports,
        string path, List<TraceabilityTest> tests, List<TraceabilityDiagnostic> diagnostics)
    {
        var attributes = method.AttributeLists.SelectMany(l => l.Attributes).ToArray();
        var framework = attributes.Select(a => TestFramework(a, imports, injectedImports))
            .FirstOrDefault(f => f != null);
        var unresolvedFramework = false;
        if (framework == null)
        {
            framework = attributes.Select(CandidateTestFramework).FirstOrDefault(f => f != null);
            unresolvedFramework = framework != null;
        }

        if (framework == null)
        {
            return;
        }

        var line = method.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        var id = MethodId(method);
        if (unresolvedFramework)
        {
            diagnostics.Add(new("TRACE010", path, line,
                $"Test-like attribute on '{id}' cannot be resolved to a framework from source/project usings."));
        }

        var features = new List<string>();
        var requirements = new List<string>();
        var targets = new List<string>();
        foreach (var attribute in attributes)
        {
            var kind = MetadataKind(attribute, imports, injectedImports);
            if (kind == null)
            {
                continue;
            }

            var args = attribute.ArgumentList?.Arguments.Select(a => a.Expression).ToArray() ?? [];
            ExpressionSyntax? expression;
            if (kind == "Native")
            {
                if (args.Length != 2 || !TryString(args[0], out var key) ||
                    key is not ("Feature" or "Requirement" or "ValidationTarget"))
                {
                    // A native property with a different name does not participate in traceability.
                    if (args.Length > 0 && TryString(args[0], out _))
                    {
                        continue;
                    }

                    diagnostics.Add(new("TRACE006", path, line,
                        $"Cannot resolve metadata key on '{attribute.Name}' from source literals."));
                    continue;
                }

                kind = key;
                expression = args[1];
            }
            else if (kind == "Requirement" && args.Length == 2 &&
                     TryString(args[0], out var featureId) && TryString(args[1], out var requirementId))
            {
                requirements.Add(featureId + "|" + requirementId);
                continue;
            }
            else
            {
                expression = args.Length == 1 ? args[0] : null;
            }

            if (expression == null || !TryString(expression, out var value))
            {
                diagnostics.Add(new("TRACE006", path, line,
                    $"Cannot resolve {kind} value on '{attribute.Name}' from source literals."));
                continue;
            }

            if (kind == "Feature") features.Add(value);
            else if (kind == "Requirement") requirements.Add(value);
            else targets.Add(value);
        }

        var implicitFeatures = requirements
            .Select(value => RequirementMetadata.TryParse(value, out var owner, out _) ? owner : null)
            .Where(owner => owner is not null).Select(owner => owner!).ToArray();
        if (features.Count == 0 && implicitFeatures.Length == 0)
        {
            diagnostics.Add(new("TRACE002", path, line, $"Test '{id}' has no method-level Feature."));
        }
        if (features.Count != features.Distinct(Order).Count())
        {
            diagnostics.Add(new("TRACE003", path, line, $"Test '{id}' has duplicate Feature annotations."));
        }

        var distinctFeatures = features.Concat(implicitFeatures).Distinct(Order).Order(Order).ToArray();
        foreach (var featureId in features.Distinct(Order))
        {
            if (!ValidId(featureId, "FEAT-"))
            {
                diagnostics.Add(new("TRACE004", path, line, $"Invalid Feature identifier '{featureId}'."));
            }
        }

        var seenLinks = new HashSet<(string Feature, string Requirement)>();
        var links = new List<TraceabilityRequirementLink>();
        foreach (var rawRequirement in requirements)
        {
            string requirement;
            string requirementFeature;
            if (RequirementMetadata.HasOwner(rawRequirement))
            {
                if (!RequirementMetadata.TryParse(rawRequirement, out requirementFeature, out requirement))
                {
                    diagnostics.Add(new("TRACE005", path, line,
                        $"Requirement link '{rawRequirement}' is malformed on '{id}'."));
                    continue;
                }
            }
            else
            {
                var matchingFeatures = distinctFeatures.Where(featureId =>
                    rawRequirement.StartsWith(featureId + "-", StringComparison.Ordinal)).ToArray();
                if (matchingFeatures.Length != 1)
                {
                    diagnostics.Add(new("TRACE005", path, line,
                        $"Legacy Requirement '{rawRequirement}' must match exactly one declared Feature on '{id}'."));
                    continue;
                }
                requirementFeature = matchingFeatures[0];
                requirement = rawRequirement;
            }

            if (!ValidId(requirement, ""))
            {
                diagnostics.Add(new("TRACE004", path, line, $"Invalid Requirement identifier '{requirement}'."));
            }
            if (!seenLinks.Add((requirementFeature, requirement)))
            {
                diagnostics.Add(new("TRACE003", path, line,
                    $"Duplicate Requirement '{requirement}' for Feature '{requirementFeature}' on '{id}'."));
            }
            links.Add(new(requirementFeature, requirement));
        }

        var targetIds = new HashSet<string>(Order);
        foreach (var target in targets)
        {
            if (!targetIds.Add(target))
            {
                diagnostics.Add(new("TRACE003", path, line, $"Duplicate ValidationTarget '{target}' on '{id}'."));
            }
            if (target.Length > 128 || !ValidId(target, ""))
            {
                diagnostics.Add(new("TRACE004", path, line, $"Invalid ValidationTarget identifier '{target}'."));
            }
        }

        var cases = BuildCases(attributes, imports, injectedImports, id, path, line,
            method.ParameterList.Parameters.Count > 0,
            method.ParameterList.Parameters.Any(parameter => parameter.AttributeLists.Count > 0), diagnostics);
        tests.Add(new(id, framework, path, line, distinctFeatures.FirstOrDefault(),
            links.Select(link => link.Requirement).Distinct(Order).Order(Order).ToArray(), cases)
        {
            ValidationTargets = targetIds.Order(Order).ToArray(),
            Features = distinctFeatures,
            RequirementLinks = links.OrderBy(link => link.Feature, Order)
                .ThenBy(link => link.Requirement, Order).ToArray()
        });
    }

    private static IEnumerable<string> TestFeatures(TraceabilityTest test) =>
        test.Features.Count == 0
            ? test.Feature is null ? [] : [test.Feature]
            : test.Features;

    private static IEnumerable<TraceabilityRequirementLink> TestLinks(TraceabilityTest test)
    {
        if (test.RequirementLinks.Count != 0)
        {
            return test.RequirementLinks;
        }

        return test.Feature is null
            ? []
            : test.Requirements.Select(requirement => new TraceabilityRequirementLink(test.Feature, requirement));
    }

    private static IReadOnlyList<TraceabilityCase> BuildCases(
        AttributeSyntax[] attributes, UsingDirectiveSyntax[] imports, string[] injectedImports,
        string id, string path, int line, bool hasParameters, bool hasParameterAttributes,
        List<TraceabilityDiagnostic> diagnostics)
    {
        var cases = new List<TraceabilityCase>();
        var rows = new HashSet<string>(Order);
        foreach (var attribute in attributes)
        {
            var name = ResolvedName(attribute.Name, imports);
            var shortName = ShortName(name);
            var inline = shortName is "InlineData" or "DataRow" or "TestCase";
            var dynamic = shortName is "MemberData" or "ClassData" or "DynamicData" or "TestCaseSource";
            if (!inline && !dynamic)
            {
                continue;
            }

            var expected = shortName switch
            {
                "InlineData" or "MemberData" or "ClassData" => "Xunit",
                "DataRow" or "DynamicData" => "Microsoft.VisualStudio.TestTools.UnitTesting",
                _ => "NUnit.Framework"
            };
            if (!InNamespace(name, expected, imports, injectedImports))
            {
                continue;
            }

            var args = attribute.ArgumentList?.Arguments
                .Select(a => a.Expression.WithoutTrivia().NormalizeWhitespace().ToFullString()).ToArray() ?? [];
            if (inline && !rows.Add(shortName + ":" + string.Join("\u001f", args)))
            {
                diagnostics.Add(new("TRACE009", path, line, $"Duplicate inline data case on '{id}'."));
            }

            cases.Add(new(id + "#" + (cases.Count + 1).ToString("D4",
                    System.Globalization.CultureInfo.InvariantCulture),
                dynamic ? "DynamicSource" : "Inline", shortName, args));
        }

        if (cases.Count > 0 && cases.All(testCase => testCase.Kind == "Inline") &&
            (hasParameterAttributes || attributes.Any(attribute =>
            {
                var name = ShortName(ResolvedName(attribute.Name, imports));
                return name.EndsWith("Data", StringComparison.Ordinal) &&
                    name is not ("InlineData" or "DataRow");
            })))
        {
            cases.Add(new(id + "#" + (cases.Count + 1).ToString("D4",
                    System.Globalization.CultureInfo.InvariantCulture),
                "Undetermined", "", Array.Empty<string>()));
        }

        if (cases.Count == 0)
        {
            var isParameterized = hasParameters || attributes.Any(a => ShortName(ResolvedName(a.Name, imports))
                is "Theory" or "DataTestMethod");
            cases.Add(new(id + "#0001", isParameterized ? "Undetermined" : "Method",
                "", Array.Empty<string>()));
        }

        return cases;
    }

    private static string? TestFramework(AttributeSyntax attribute, UsingDirectiveSyntax[] imports,
        string[] injectedImports)
    {
        var name = ResolvedName(attribute.Name, imports);
        var shortName = ShortName(name);
        if (shortName is "TestMethod" or "DataTestMethod" &&
            InNamespace(name, "Microsoft.VisualStudio.TestTools.UnitTesting", imports, injectedImports))
            return "MSTest";
        if (shortName is "Fact" or "Theory" &&
            InNamespace(name, "Xunit", imports, injectedImports))
            return "xUnit v2/v3";
        if (shortName is "Test" or "TestCase" or "TestCaseSource" or "Theory" &&
            InNamespace(name, "NUnit.Framework", imports, injectedImports))
            return "NUnit";
        return null;
    }

    private static string? CandidateTestFramework(AttributeSyntax attribute)
    {
        var name = attribute.Name.ToString();
        if (name.Contains('.'))
            return null;
        return ShortName(name) switch
        {
            "Fact" => "xUnit v2/v3 (unresolved)",
            "TestMethod" or "DataTestMethod" => "MSTest (unresolved)",
            "Test" or "TestCase" or "TestCaseSource" => "NUnit (unresolved)",
            "Theory" => "xUnit/NUnit (unresolved)",
            _ => null
        };
    }

    private static string? MetadataKind(AttributeSyntax attribute, UsingDirectiveSyntax[] imports,
        string[] injectedImports)
    {
        var name = ResolvedName(attribute.Name, imports);
        var shortName = ShortName(name);
        if (shortName is "TestProperty" &&
            InNamespace(name, "Microsoft.VisualStudio.TestTools.UnitTesting", imports, injectedImports) ||
            shortName is "Trait" && InNamespace(name, "Xunit", imports, injectedImports) ||
            shortName is "Property" && InNamespace(name, "NUnit.Framework", imports, injectedImports))
            return "Native";
        if (shortName is not ("Feature" or "Requirement" or "ValidationTarget"))
            return null;
        foreach (var adapter in new[] { "XunitV2", "XunitV3", "NUnit" })
        {
            if (InNamespace(name, "Mauve.Governance.Testing." + adapter, imports, injectedImports))
                return shortName;
        }

        return null;
    }

    private static string ResolvedName(NameSyntax name, UsingDirectiveSyntax[] imports)
    {
        var text = name.ToString().Replace("global::", "", StringComparison.Ordinal);
        var first = text.Split('.')[0];
        var alias = imports.FirstOrDefault(u => u.Alias?.Name.Identifier.ValueText == first);
        if (alias != null)
            return alias.Name + text[first.Length..];
        return text.EndsWith("Attribute", StringComparison.Ordinal) ? text[..^9] : text;
    }

    private static string ShortName(string name)
    {
        var value = name.Split('.').Last();
        return value.EndsWith("Attribute", StringComparison.Ordinal) ? value[..^9] : value;
    }

    private static bool InNamespace(string name, string ns, UsingDirectiveSyntax[] imports,
        string[] injectedImports)
    {
        if (name.StartsWith(ns + ".", StringComparison.Ordinal) &&
            !name[(ns.Length + 1)..].Contains('.'))
            return true;
        if (name.Contains('.'))
            return false;
        return injectedImports.Contains(ns, Order) ||
            imports.Any(u => u.Alias == null &&
                u.Name?.ToString().Replace("global::", "", StringComparison.Ordinal) == ns);
    }

    private static bool TryString(ExpressionSyntax expression, out string value)
    {
        if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
        {
            value = literal.Token.ValueText;
            return true;
        }

        if (expression is MemberAccessExpressionSyntax member &&
            member.Name.Identifier.ValueText is "Feature" or "Requirement" or "ValidationTarget" &&
            (member.Expression.ToString().EndsWith("TestMetadata", StringComparison.Ordinal) ||
             member.Expression.ToString().EndsWith("Metadata", StringComparison.Ordinal)))
        {
            value = member.Name.Identifier.ValueText;
            return true;
        }

        value = "";
        return false;
    }

    private static string MethodId(MethodDeclarationSyntax method)
    {
        var namespaces = method.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
            .Reverse().Select(n => n.Name.ToString());
        var types = method.Ancestors().OfType<TypeDeclarationSyntax>()
            .Reverse().Select(t => t.Identifier.ValueText +
                Arity(t.TypeParameterList?.Parameters.Count ?? 0));
        var prefix = string.Join(".", namespaces.Concat(types));
        var parameters = string.Join(",", method.ParameterList.Parameters
            .Select(p => p.Type?.NormalizeWhitespace().ToFullString() ?? "?"));
        return (prefix.Length == 0 ? "" : prefix + ".") + method.Identifier.ValueText +
            Arity(method.TypeParameterList?.Parameters.Count ?? 0) + "(" + parameters + ")";
    }

    private static string Arity(int count) => count == 0 ? "" :
        "`" + count.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static bool ValidId(string value, string prefix)
    {
        if (!value.StartsWith(prefix, StringComparison.Ordinal))
            return false;
        var suffix = value.AsSpan(prefix.Length);
        if (suffix.Length == 0 || !Alphanumeric(suffix[0]) || !Alphanumeric(suffix[^1]))
            return false;
        return suffix.ToArray().All(c => Alphanumeric(c) || c is '-' or '_' or '.');
    }

    private static bool Alphanumeric(char c) =>
        c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9';
}
