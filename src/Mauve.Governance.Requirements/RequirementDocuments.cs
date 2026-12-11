using Markdig;
using Markdig.Syntax;
using System.Text;
using System.Text.RegularExpressions;

namespace Mauve.Governance.Requirements;

public sealed record TargetApplicability(
    IReadOnlyDictionary<string, IReadOnlySet<string>> Features,
    IReadOnlyDictionary<string, IReadOnlySet<string>> Requirements)
{
    public IReadOnlyDictionary<string, string> RequirementFeatures { get; init; } =
        new Dictionary<string, string>(StringComparer.Ordinal);
}

public static class RequirementDocuments
{
    private const int MaxDocumentBytes = 1024 * 1024;
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly string[] ActiveSections =
    [
        "Status", "Capability", "Context", "Requirements",
        "Metrics Impact", "Verification", "Diagrams"
    ];

    private static readonly string[] ExtensionSections = ["Design", "Implementation Plan"];

    public static void Validate(string root, bool strictPlanned = false)
        => ValidateCore(root, strictPlanned, new Counts());

    public static IReadOnlySet<string> GetActiveRequirementIds(string root)
        => ValidateCore(root, strictPlanned: false, new Counts());

    public static IReadOnlyDictionary<string, RequirementDefinition> GetRequirementInventory(string root)
    {
        var counts = new Counts();
        ValidateCore(root, strictPlanned: false, counts);
        return counts.RequirementDefinitions;
    }

    public static RequirementSummary Summarize(string root, bool strictPlanned = false)
    {
        var counts = new Counts();
        ValidateCore(root, strictPlanned, counts);
        return new RequirementSummary(counts.ActiveDocuments, counts.ActiveRequirements,
            counts.PlannedDocuments, counts.PlannedRequirements);
    }

    public static RequirementFeatureSummaries SummarizeFeatures(string root, bool strictPlanned = false)
    {
        var counts = new Counts();
        ValidateCore(root, strictPlanned, counts);
        return new(FeatureSummaries(counts.ActiveFeatures), FeatureSummaries(counts.PlannedFeatures));
    }

    /// <summary>Read titles from validated feature documents, preferring active feature titles.
    /// A null feature title indicates conflicting titles within the selected lifecycle.</summary>
    public static FeatureDocumentTitles GetTitles(string root)
    {
        var counts = new Counts { CollectTitles = true };
        ValidateCore(root, strictPlanned: false, counts);
        var features = new Dictionary<string, string?>(counts.PlannedTitles, StringComparer.Ordinal);
        foreach (var (id, title) in counts.ActiveTitles)
        {
            features[id] = title;
        }
        return new(features, counts.RequirementTitles);
    }

    public static TargetApplicability GetTargetApplicability(
        string root, IEnumerable<string> targetIds, bool strictPlanned = false)
    {
        ArgumentNullException.ThrowIfNull(targetIds);
        var targets = new HashSet<string>(targetIds, StringComparer.Ordinal);
        if (targets.Count == 0 || targets.Any(static id => !ValidationTargets.IsValidId(id)))
        {
            throw new InvalidDataException("Validation target catalog is empty or invalid.");
        }
        var counts = new Counts { Targets = targets };
        ValidateCore(root, strictPlanned, counts);
        return new(counts.FeatureTargets, counts.RequirementTargets) { RequirementFeatures = counts.RequirementFeatures };
    }

    private static readonly string[] MetricLabels =
        ["Instruments", "Emission points", "Tags", "Privacy", "Dashboards", "Tests"];

    private sealed record DeclarationOrigin(string Path, int Line);
    private sealed record MetricValue(string Label, string Value, int Line);

    private sealed class Counts
    {
        public readonly Dictionary<string, DeclarationOrigin> Declared = new(StringComparer.Ordinal);
        public readonly Dictionary<string, IReadOnlySet<string>> FeatureTargets = new(StringComparer.Ordinal);
        public readonly Dictionary<string, IReadOnlySet<string>> RequirementTargets = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> RequirementFeatures = new(StringComparer.Ordinal);
        public readonly Dictionary<string, RequirementDefinition> RequirementDefinitions =
            new(StringComparer.Ordinal);
        public readonly Dictionary<string, int> ActiveFeatures = new(StringComparer.Ordinal);
        public readonly Dictionary<string, int> PlannedFeatures = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string?> ActiveTitles = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string?> PlannedTitles = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string?> RequirementTitles = new(StringComparer.Ordinal);
        public bool CollectTitles;
        public HashSet<string>? Targets;
        public int ActiveDocuments;
        public int ActiveRequirements;
        public int PlannedDocuments;
        public int PlannedRequirements;
    }

    private static IReadOnlySet<string> ValidateCore(string root, bool strictPlanned, Counts counts)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (!Directory.Exists(root) || IsLink(root))
        {
            throw new InvalidDataException("Repository root must be an existing, non-linked directory.");
        }

        var docs = Path.Combine(root, "docs");
        if (Directory.Exists(docs) && IsLink(docs))
        {
            throw new InvalidDataException("Feature document parent directory must not be a symlink.");
        }

        var requirementsRoot = Path.Combine(root, "docs", "Requirements");
        if (!Directory.Exists(requirementsRoot))
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }

        var plannedRoot = Path.Combine(requirementsRoot, "Planned");
        if (IsLink(requirementsRoot) || Directory.Exists(plannedRoot) && IsLink(plannedRoot))
        {
            throw new InvalidDataException("Feature document directories must not be symlinks.");
        }

        var activeReadme = Path.Combine(requirementsRoot, "README.md");
        var plannedReadme = Path.Combine(plannedRoot, "README.md");
        if (!File.Exists(activeReadme) || !Directory.Exists(plannedRoot) ||
            !File.Exists(plannedReadme))
        {
            throw new InvalidDataException("Feature lifecycle requires README files in docs/Requirements and its Planned directory.");
        }

        if (IsLink(activeReadme) || IsLink(plannedReadme))
        {
            throw new InvalidDataException("Feature lifecycle README files must not be symlinks.");
        }

        var claimed = new HashSet<string>(StringComparer.Ordinal);
        var active = new HashSet<string>(StringComparer.Ordinal);
        CheckFiles(requirementsRoot, planned: false, strictPlanned, counts, claimed, active);
        CheckFiles(plannedRoot, planned: true, strictPlanned, counts, claimed, active);
        return active;
    }

    internal static string ReadBounded(Stream stream)
    {
        if (stream.Length > MaxDocumentBytes)
        {
            throw new InvalidDataException("Feature document exceeds the 1 MiB limit.");
        }

        var bytes = new byte[MaxDocumentBytes + 1];
        var count = 0;
        while (count < bytes.Length)
        {
            var read = stream.Read(bytes.AsSpan(count));
            if (read == 0)
            {
                break;
            }

            count += read;
        }

        if (count > MaxDocumentBytes)
        {
            throw new InvalidDataException("Feature document exceeds the 1 MiB limit.");
        }

        var offset = count >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        try
        {
            return Utf8.GetString(bytes.AsSpan(offset, count - offset));
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException("Feature document must be valid UTF-8.", exception);
        }
    }

    private static void CheckFiles(string directory, bool planned, bool strictPlanned, Counts counts,
        HashSet<string> claimed, HashSet<string> active)
    {
        foreach (var path in Directory.EnumerateFiles(directory, "FEAT-*.md").Order(StringComparer.Ordinal))
        {
            if (IsLink(path))
            {
                throw new InvalidDataException("Feature documents must not be symlinks.");
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var source = ReadBounded(stream);
            var first = source.Split('\n', 2)[0].TrimEnd('\r');
            if (!first.StartsWith("# FEAT-", StringComparison.Ordinal))
            {
                throw new InvalidDataException("Feature document must begin with an owning FEAT heading.");
            }

            var feature = first[2..].Split([':', ' '], 2)[0];
            if (feature.Length <= 5 || !ValidSuffix(feature.AsSpan(5)) ||
                !Path.GetFileName(path).StartsWith(feature + "-", StringComparison.Ordinal))
            {
                throw new InvalidDataException("Feature heading must match its document filename.");
            }

            var blocks = Markdown.Parse(source).ToArray();
            if (blocks.Length == 0 || blocks[0] is not HeadingBlock { Level: 1 } firstHeading ||
                firstHeading.Span.Start != 0)
            {
                throw new InvalidDataException("Feature document must begin with an owning FEAT heading.");
            }

            var sections = blocks.OfType<HeadingBlock>().Where(static heading => heading.Level == 2)
                .Select(heading => HeadingText(source, heading)).ToArray();
            var structural = !planned || strictPlanned;
            if (structural && !HasValidSections(sections))
            {
                throw new InvalidDataException(planned
                    ? "Strict planned feature sections are missing or out of order."
                    : "Active feature sections are missing or out of order.");
            }

            if (planned)
            {
                counts.PlannedDocuments++;
            }
            else
            {
                counts.ActiveDocuments++;
            }
            var featureRequirements = planned ? counts.PlannedFeatures : counts.ActiveFeatures;
            featureRequirements.TryAdd(feature, 0);
            if (counts.CollectTitles)
            {
                var featureTitle = first[(2 + feature.Length)..].Trim().TrimStart(':').Trim();
                if (featureTitle.Length != 0)
                {
                    var titles = planned ? counts.PlannedTitles : counts.ActiveTitles;
                    if (titles.TryGetValue(feature, out var existing) && existing != featureTitle)
                    {
                        titles[feature] = null;
                    }
                    else
                    {
                        titles[feature] = featureTitle;
                    }
                }
            }

            CheckDeclarations(source, blocks, structural, counts.Declared, path);
            var targetDeclarations = counts.Targets is null ? null : ReadTargets(source, blocks, counts.Targets);
            var targets = targetDeclarations?.Feature;
            if (!planned && targets is not null)
            {
                if (counts.FeatureTargets.TryGetValue(feature, out var existing) &&
                    !existing.SetEquals(targets))
                {
                    throw new InvalidDataException($"Feature {feature} has conflicting validation targets.");
                }
                counts.FeatureTargets[feature] = targets;
            }

            if (planned && !blocks.OfType<ParagraphBlock>()
                .Any(paragraph => ParagraphLines(source, paragraph)
                    .Any(static line => line.Contains("**PLANNED**", StringComparison.Ordinal))))
            {
                throw new InvalidDataException("A planned feature must explicitly declare PLANNED status.");
            }

            var requirements = 0;
            for (var index = 0; index < blocks.Length; index++)
            {
                if (blocks[index] is not HeadingBlock { Level: 3 } heading ||
                    !HeadingText(source, heading).StartsWith("FEAT-", StringComparison.Ordinal))
                {
                    continue;
                }

                var title = HeadingText(source, heading);
                var id = title.Split(' ', 2)[0];
                if (id.Length <= feature.Length + 1 ||
                    !id.StartsWith(feature + "-", StringComparison.Ordinal) ||
                    !ValidSuffix(id.AsSpan(feature.Length + 1)) ||
                    !claimed.Add(id))
                {
                    throw new InvalidDataException("Duplicate, malformed or cross-feature requirement ID.");
                }

                if (counts.CollectTitles)
                {
                    var requirementTitle = title[id.Length..].Trim().TrimStart('-').Trim();
                    if (requirementTitle.Length != 0)
                    {
                        counts.RequirementTitles.Add(id, requirementTitle);
                    }
                }
                requirements++;
                counts.RequirementDefinitions.Add(id, new RequirementDefinition(id, feature, planned));
                if (planned)
                {
                    counts.PlannedRequirements++;
                }
                else
                {
                    counts.ActiveRequirements++;
                    active.Add(id);
                    if (targets is not null)
                    {
                        counts.RequirementTargets.Add(id,
                            targetDeclarations!.Requirements.GetValueOrDefault(index) ?? targets);
                        counts.RequirementFeatures.Add(id, feature);
                    }
                }
                featureRequirements[feature]++;

                if (planned && !strictPlanned)
                {
                    continue;
                }

                var security = false;
                var acceptance = false;
                for (var next = index + 1; next < blocks.Length; next++)
                {
                    if (blocks[next] is HeadingBlock { Level: 2 or 3 })
                    {
                        break;
                    }

                    if (blocks[next] is ParagraphBlock paragraph)
                    {
                        foreach (var line in ParagraphLines(source, paragraph))
                        {
                            security |= line.StartsWith("**Security:**", StringComparison.Ordinal);
                            acceptance |= line.StartsWith("**Acceptance:**", StringComparison.Ordinal);
                        }
                    }
                }

                if (!security || !acceptance)
                {
                    throw new InvalidDataException(planned
                        ? "Strict planned requirement needs Security and Acceptance lines."
                        : "Active requirement needs Security and Acceptance evidence.");
                }
            }

            if (structural && requirements == 0)
            {
                throw new InvalidDataException(planned
                    ? "Strict planned feature document must own a requirement."
                    : "Active feature document must own a requirement.");
            }
        }
    }

    private static IReadOnlyList<FeatureRequirementSummary> FeatureSummaries(
        IReadOnlyDictionary<string, int> features) =>
        Array.AsReadOnly(features.OrderBy(static pair => pair.Key, StringComparer.Ordinal)
            .Select(static pair => new FeatureRequirementSummary(
                pair.Key, pair.Value)).ToArray());

    private sealed record TargetDeclarations(
        IReadOnlySet<string> Feature, IReadOnlyDictionary<int, IReadOnlySet<string>> Requirements);

    private static TargetDeclarations ReadTargets(string source, Block[] blocks, HashSet<string> catalog)
    {
        const string prefix = "**Validation targets:**";
        string? featureValue = null;
        var requirementValues = new Dictionary<int, string>();
        var section = string.Empty;
        var requirementIndex = -1;
        for (var index = 0; index < blocks.Length; index++)
        {
            var block = blocks[index];
            if (block is HeadingBlock { Level: 2 } heading)
            {
                section = HeadingText(source, heading);
                requirementIndex = -1;
            }
            else if (block is HeadingBlock { Level: 3 } requirement)
            {
                requirementIndex = section == "Requirements" &&
                    HeadingText(source, requirement).StartsWith("FEAT-", StringComparison.Ordinal) ? index : -1;
            }
            else if (block is ParagraphBlock paragraph)
            {
                foreach (var line in ParagraphLines(source, paragraph))
                {
                    if (!line.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        continue;
                    }
                    var value = line[prefix.Length..].Trim();
                    if (section == "Status" && requirementIndex < 0 && featureValue is null)
                    {
                        featureValue = value;
                    }
                    else if (section != "Requirements" || requirementIndex < 0 ||
                        !requirementValues.TryAdd(requirementIndex, value))
                    {
                        throw new InvalidDataException(
                            "Validation targets must occur at most once in Status or under each requirement.");
                    }
                }
            }
        }
        var featureTargets = ParseTargets(featureValue, catalog, "Feature");
        var requirements = requirementValues.ToDictionary(pair => pair.Key,
            pair => ParseTargets(pair.Value, featureTargets, "Requirement"));
        return new(featureTargets, requirements);
    }

    private static IReadOnlySet<string> ParseTargets(string? value, IReadOnlySet<string> allowed, string scope)
    {
        if (value is null)
        {
            return new HashSet<string>(allowed, StringComparer.Ordinal);
        }
        if (!Regex.IsMatch(value, @"\A`[A-Za-z0-9][A-Za-z0-9._-]*`(?:\s*,\s*`[A-Za-z0-9][A-Za-z0-9._-]*`)*\z",
                RegexOptions.CultureInvariant | RegexOptions.NonBacktracking))
        {
            throw new InvalidDataException("Validation targets must be comma-separated backticked IDs.");
        }
        var ids = value.Split(',').Select(static item => item.Trim().Trim('`')).ToArray();
        if (ids.Any(id => !ValidationTargets.IsValidId(id) || !allowed.Contains(id)) ||
            ids.Distinct(StringComparer.Ordinal).Count() != ids.Length)
        {
            throw new InvalidDataException($"{scope} has unknown, inapplicable or duplicate validation targets.");
        }
        return new HashSet<string>(ids, StringComparer.Ordinal);
    }

    // Instruments and Diagnostics are declared in backticks under bold labels; declarations must be
    // unique across all feature documents. Active documents must always state their instruments.
    private static void CheckDeclarations(string source, Block[] blocks, bool structural,
        Dictionary<string, DeclarationOrigin> declared, string path)
    {
        var section = string.Empty;
        foreach (var block in blocks)
        {
            if (block is HeadingBlock { Level: 2 } heading)
            {
                section = HeadingText(source, heading);
                continue;
            }

            if (block is not ParagraphBlock paragraph)
            {
                continue;
            }

            foreach (var line in ParagraphLines(source, paragraph))
            {
                if (line.StartsWith("**Diagnostics:**", StringComparison.Ordinal))
                {
                    var lineNumber = LineNumber(source, paragraph.Span.Start);
                    Declare(line["**Diagnostics:**".Length..], "diagnostic", declared,
                        new DeclarationOrigin(path, lineNumber));
                }
            }
        }

        var metrics = ReadMetricValues(source, blocks);
        foreach (var diagnostic in metrics.Where(value => value.Label == "Diagnostics"))
        {
            Declare(diagnostic.Value, "diagnostic", declared,
                new DeclarationOrigin(path, diagnostic.Line));
        }

        var instrument = metrics.FirstOrDefault(value => value.Label == "Instruments");
        if (instrument is null && structural)
            throw new InvalidDataException("Metrics Impact needs an **Instruments:** line (use 'none' with a reason).");
        if (instrument is null)
            return;
        if (IsNone(instrument.Value))
        {
            if (structural && instrument.Value.Trim()[4..].Trim(' ', '-', '\u2013', '\u2014', ':', '.').Length == 0)
                throw new InvalidDataException("An **Instruments:** none declaration needs a reason.");
            return;
        }

        var instrumentNames = InstrumentNames(instrument);
        if (instrumentNames.Count == 0)
            throw new InvalidDataException("Each instrument declaration needs a backticked name or a top-level list of backticked names.");
        foreach (var name in instrumentNames)
        {
            Declare(name, "instrument", declared, new DeclarationOrigin(path, instrument.Line));
        }

        if (!structural)
            return;
        if (metrics.GroupBy(value => value.Label, StringComparer.Ordinal).Any(group => group.Count() > 1))
            throw new InvalidDataException("Metrics Impact contains a duplicate labeled value.");
        var parsedLabels = metrics.ToDictionary(value => value.Label, StringComparer.Ordinal);
        if (MetricLabels.Any(label => !parsedLabels.TryGetValue(label, out var value) ||
                                      string.IsNullOrWhiteSpace(value.Value)))
        {
            throw new InvalidDataException("Metrics Impact with instruments needs non-empty Instruments, Emission points, Tags, Privacy, Dashboards and Tests values.");
        }

    }

    private static List<MetricValue> ReadMetricValues(string source, Block[] blocks)
    {
        var headingIndex = Array.FindIndex(blocks,
            block => block is HeadingBlock { Level: 2 } heading &&
                HeadingText(source, heading) == "Metrics Impact");
        if (headingIndex < 0)
            return [];
        var heading = (HeadingBlock)blocks[headingIndex];
        var start = source.IndexOf('\n', heading.Span.Start);
        start = start < 0 ? source.Length : start + 1;
        var nextHeading = blocks.Skip(headingIndex + 1).OfType<HeadingBlock>()
            .FirstOrDefault(block => block.Level == 2);
        var end = nextHeading?.Span.Start ?? source.Length;
        var sectionBlocks = blocks.Skip(headingIndex + 1)
            .TakeWhile(block => block is not HeadingBlock { Level: 2 }).ToArray();
        var text = source[start..end].ToCharArray();
        foreach (var block in sectionBlocks.SelectMany(Descendants).OfType<CodeBlock>())
        {
            var codeStart = Math.Max(block.Span.Start, start);
            var codeEnd = Math.Min(block.Span.End + 1, end);
            for (var offset = codeStart; offset < codeEnd; offset++)
            {
                if (text[offset - start] is not ('\r' or '\n'))
                    text[offset - start] = ' ';
            }
        }
        var lines = new string(text).Split('\n');
        var firstLine = LineNumber(source, start);
        var values = new List<MetricValue>();
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd('\r');
            var label = MetricLabel(line);
            if (label is null)
                continue;
            var prefix = $"**{label}:**";
            var content = new StringBuilder(line[prefix.Length..]);
            var valueLine = firstLine + index;
            for (var next = index + 1; next < lines.Length && MetricLabel(lines[next].TrimEnd('\r')) is null; next++)
            {
                content.Append('\n').Append(lines[next].TrimEnd('\r'));
                index = next;
            }
            values.Add(new MetricValue(label, content.ToString().Trim(), valueLine));
        }
        return values;
    }

    private static IEnumerable<Block> Descendants(Block block)
    {
        yield return block;
        if (block is not ContainerBlock container)
            yield break;
        foreach (var child in container)
        {
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    private static string? MetricLabel(string line)
    {
        foreach (var label in MetricLabels)
        {
            if (line.StartsWith($"**{label}:**", StringComparison.Ordinal))
                return label;
        }
        return null;
    }

    private static List<string> InstrumentNames(MetricValue value)
    {
        var names = new List<string>();
        var lines = value.Value.Split('\n');
        foreach (var raw in lines)
        {
            var indent = raw.Length - raw.TrimStart().Length;
            var line = raw.TrimStart();
            if (line.Length == 0)
                continue;
            if (line.StartsWith("- ", StringComparison.Ordinal) ||
                line.StartsWith("* ", StringComparison.Ordinal) ||
                line.StartsWith("+ ", StringComparison.Ordinal))
            {
                if (indent != 0)
                    continue;
                line = line[2..];
            }

            if (!line.StartsWith('`') && !line.StartsWith(", `", StringComparison.Ordinal))
            {
                if (indent == 0 && line.Contains('`'))
                    throw new InvalidDataException("Instrument declarations must use backticked names or a top-level list of backticked names.");
                continue;
            }

            var inline = Regex.Match(line,
                @"\A(?:,\s*)?`(?<first>[^`]+)`(?:\s*,\s*`(?<next>[^`]+)`)*\s*,?\z",
                RegexOptions.CultureInvariant);
            if (!inline.Success)
            {
                throw new InvalidDataException(
                    "Instrument declarations must use backticked names separated by commas or a top-level list of backticked names.");
            }
            names.Add(inline.Groups["first"].Value.Trim());
            names.AddRange(inline.Groups["next"].Captures.Select(capture => capture.Value.Trim()));
        }
        return names.Where(name => name.Length != 0).ToList();
    }

    private static void Declare(string value, string kind, Dictionary<string, DeclarationOrigin> declared,
        DeclarationOrigin origin)
    {
        if (IsNone(value))
            return;

        var names = kind == "instrument" ? new List<string> { value } : BacktickSpans(value);
        if (names.Count == 0)
            throw new InvalidDataException($"Each {kind} declaration needs at least one backticked name or 'none'.");

        foreach (var name in names)
        {
            if (!declared.TryAdd(kind + ":" + name, origin))
            {
                var previous = declared[kind + ":" + name];
                throw new InvalidDataException(
                    $"Duplicate {kind} declaration '{name}' at {origin.Path}:{origin.Line}; " +
                    $"first declared at {previous.Path}:{previous.Line}.");
            }
        }
    }

    private static int LineNumber(string source, int offset)
    {
        var count = 1;
        foreach (var character in source.AsSpan(0, Math.Clamp(offset, 0, source.Length)))
            if (character == '\n')
                count++;
        return count;
    }

    private static bool IsNone(string value)
    {
        var trimmed = value.Trim();
        return trimmed.StartsWith("none", StringComparison.OrdinalIgnoreCase) &&
            (trimmed.Length == 4 || !char.IsLetterOrDigit(trimmed[4]));
    }

    private static List<string> BacktickSpans(string value)
    {
        var spans = new List<string>();
        var start = -1;
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != '`')
            {
                continue;
            }

            if (start < 0)
            {
                start = index + 1;
                continue;
            }

            var name = value[start..index].Trim();
            if (name.Length > 0)
            {
                spans.Add(name);
            }

            start = -1;
        }

        return spans;
    }

    // Design and Implementation Plan are the only extension sections: optional, once each, in that
    // order, between Requirements and Metrics Impact.
    private static bool HasValidSections(string[] sections)
    {
        var core = sections.Where(static name => !ExtensionSections.Contains(name, StringComparer.Ordinal)).ToArray();
        if (!core.SequenceEqual(ActiveSections))
        {
            return false;
        }

        var extensions = sections.Where(static name => ExtensionSections.Contains(name, StringComparer.Ordinal)).ToArray();
        if (!extensions.SequenceEqual(ExtensionSections.Where(extensions.Contains)))
        {
            return false;
        }

        var requirements = Array.IndexOf(sections, "Requirements");
        var metrics = Array.IndexOf(sections, "Metrics Impact");
        return extensions.All(name =>
        {
            var index = Array.IndexOf(sections, name);
            return index > requirements && index < metrics;
        });
    }

    private static string HeadingText(string source, HeadingBlock heading)
    {
        var start = heading.Span.Start;
        var end = source.IndexOf('\n', start);
        var text = source[start..(end < 0 ? source.Length : end)].TrimEnd('\r');
        if (text.StartsWith(new string('#', heading.Level) + " ", StringComparison.Ordinal))
        {
            return text[(heading.Level + 1)..].Trim();
        }

        return text.Trim();
    }

    private static IEnumerable<string> ParagraphLines(string source, ParagraphBlock paragraph)
    {
        var text = source.AsSpan(paragraph.Span.Start, paragraph.Span.Length);
        foreach (var line in text.ToString().Split('\n'))
        {
            yield return line.TrimEnd('\r');
        }
    }

    private static bool IsLink(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static bool ValidSuffix(ReadOnlySpan<char> suffix)
    {
        if (suffix.Length is < 1 or > 128 ||
            !Alphanumeric(suffix[0]) || !Alphanumeric(suffix[^1]))
        {
            return false;
        }

        foreach (var character in suffix)
        {
            if (!Alphanumeric(character) && character is not ('-' or '_' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Alphanumeric(char value) =>
        value is >= '0' and <= '9' or >= 'A' and <= 'Z' or >= 'a' and <= 'z';
}

public sealed record RequirementSummary(
    int ActiveDocuments, int ActiveRequirements, int PlannedDocuments, int PlannedRequirements);

public sealed record FeatureRequirementSummary(string FeatureId, int Requirements);

public sealed record RequirementFeatureSummaries(
    IReadOnlyList<FeatureRequirementSummary> Active, IReadOnlyList<FeatureRequirementSummary> Planned);

public sealed record FeatureDocumentTitles(
    IReadOnlyDictionary<string, string?> Features, IReadOnlyDictionary<string, string?> Requirements);

public sealed record RequirementDefinition(string Id, string FeatureId, bool IsPlanned);
