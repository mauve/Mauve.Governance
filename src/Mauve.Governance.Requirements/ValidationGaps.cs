using Markdig;
using Markdig.Extensions.Tables;
using System.Text.RegularExpressions;
#if NETSTANDARD2_0
using ReadOnlyStringSet = System.Collections.Generic.ISet<string>;
using CalendarDate = System.DateTime;
#else
using ReadOnlyStringSet = System.Collections.Generic.IReadOnlySet<string>;
using CalendarDate = System.DateOnly;
#endif

namespace Mauve.Governance.Requirements;

public enum ValidationMethod
{
    Missing,
    Manual,
    PortableAutomated,
    EnvironmentGatedAutomated,
    Waived
}

public sealed record ValidationGap(string RequirementId, ValidationMethod Method,
    string EvidenceOrProcedure, string Owner, string Prerequisites, string Details)
{
    public IReadOnlyList<string> ValidationTargets { get; init; } = Array.Empty<string>();
}

public static class ValidationGaps
{
    private static readonly string[] ValidationMethodLabels =
    [
        "missing", "manual", "portable automated", "environment-gated automated", "waived"
    ];

    private static readonly string[] Columns =
    [
        "Requirement", "Validation method", "Evidence or procedure", "Owner",
        "Environment / prerequisites", "Gap or waiver details"
    ];
    private static readonly string[] TargetColumns =
    [
        "Requirement", "Validation method", "Evidence or procedure", "Owner",
        "Validation targets", "Prerequisites", "Gap or waiver details"
    ];
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();
    private static readonly Regex Waiver = new(
        @"^approver:\s*(?<approver>[^;]+);\s*reason:\s*(?<reason>[^;]+);\s*expiry:\s*(?<expiry>\d{4}-\d{2}-\d{2})$",
#if NETSTANDARD2_0
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
#else
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
#endif

    public static IReadOnlyList<ValidationGap> Validate(string root,
        IEnumerable<string>? sourceRequirementIds = null, CalendarDate? today = null)
        => ValidateCore(root, sourceRequirementIds, null, null, today, allowMissing: false);

    public static IReadOnlyList<ValidationGap> Validate(string root, TargetApplicability applicability,
        IEnumerable<(string RequirementId, string Target)> sourceLinks, CalendarDate? today = null)
    {
        if (applicability is null) throw new ArgumentNullException(nameof(applicability));
        if (sourceLinks is null) throw new ArgumentNullException(nameof(sourceLinks));
        var links = new HashSet<(string RequirementId, string Target)>(sourceLinks);
        return ValidateCore(root, links.Select(link => link.RequirementId), applicability, links, today,
            allowMissing: false);
    }

    public static IReadOnlyList<ValidationGap> ReadForReport(string root, TargetApplicability applicability,
        IEnumerable<(string RequirementId, string Target)> sourceLinks, CalendarDate? today = null)
    {
        if (applicability is null) throw new ArgumentNullException(nameof(applicability));
        if (sourceLinks is null) throw new ArgumentNullException(nameof(sourceLinks));
        var links = new HashSet<(string RequirementId, string Target)>(sourceLinks);
        return ValidateCore(root, links.Select(link => link.RequirementId), applicability, links, today,
            allowMissing: true);
    }

    private static IReadOnlyList<ValidationGap> ValidateCore(string root,
        IEnumerable<string>? sourceRequirementIds, TargetApplicability? applicability,
        HashSet<(string RequirementId, string Target)>? sourceLinks, CalendarDate? today, bool allowMissing)
    {
        if (root is null) throw new ArgumentNullException(nameof(root));
        var active = RequirementDocuments.GetActiveRequirementIds(root);
        var annotated = new HashSet<string>(sourceRequirementIds ?? [], StringComparer.Ordinal);
        var configuredTargets = applicability is null
            ? null
            : new HashSet<string>(ValidationTargets.Load(root).Select(static target => target.Id), StringComparer.Ordinal);
        if (active.Count > 0 && !annotated.IsSubsetOf(active))
        {
            throw new InvalidDataException("Source traceability contains an unknown or planned requirement ID.");
        }

        var docs = Path.Combine(root, "docs");
        var path = Path.Combine(docs, "validation-gaps.md");
        if (!Directory.Exists(docs))
        {
            if (!Directory.Exists(root) || IsLink(root))
            {
                throw new InvalidDataException("Repository root is missing or linked.");
            }

            return Array.Empty<ValidationGap>();
        }

        if (IsLink(root) || IsLink(docs) ||
            !File.Exists(path) || IsLink(path))
        {
            throw new InvalidDataException("Validation gaps ledger is missing or linked.");
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var source = RequirementDocuments.ReadBounded(stream);
        var entries = new List<ValidationGap>();
        var tables = Markdown.Parse(source, Pipeline).OfType<Table>().ToArray();
        var ledgerTables = 0;
        foreach (var table in tables)
        {
            var lines = source.AsSpan(table.Span.Start, table.Span.Length).ToString()
                .Split('\n').Select(line => line.TrimEnd('\r')).ToArray();
            var heading = Cells(lines[0]);
            var columns = applicability is null ? Columns : TargetColumns;
            if (heading is not null && heading.Length > 0 &&
                heading[0].Equals("Requirement", StringComparison.Ordinal) &&
                !heading.SequenceEqual(columns))
            {
                throw new InvalidDataException("Validation gaps ledger columns are malformed.");
            }

            if (heading is null || !heading.SequenceEqual(columns))
            {
                continue;
            }

            ledgerTables++;
            if (lines.Length < 2 || Cells(lines[1]) is not { } divider || divider.Length != columns.Length ||
                divider.Any(cell => !Regex.IsMatch(cell, @"^:?-{3,}:?$")))
            {
                throw new InvalidDataException("Validation gaps ledger has a malformed table separator.");
            }

            foreach (var line in lines.Skip(2).Where(line => !string.IsNullOrWhiteSpace(line)))
            {
                var cells = Cells(line);
                if (cells is null || cells.Length != columns.Length || cells.Any(cell => cell.Contains('\n')))
                {
                    throw new InvalidDataException("Validation gaps ledger has a malformed row.");
                }

                entries.Add(ParseRow(cells, root, active, annotated, applicability, configuredTargets,
                    sourceLinks, allowMissing,
                    today ?? CurrentDate()));
            }
        }

        if (ledgerTables != 1)
        {
            throw new InvalidDataException("Validation gaps ledger must contain exactly one correctly formatted table.");
        }

        if (!allowMissing)
        {
            var missingCombinations = new List<(string RequirementId, string Target)>();
            foreach (var id in active.OrderBy(static id => id, StringComparer.Ordinal))
            {
                var rows = entries.Where(entry => entry.RequirementId == id).ToArray();
                if (applicability is null)
                {
                    if (rows.Length == 0 || rows.All(entry => entry.Method == ValidationMethod.Missing))
                    {
                        throw new InvalidDataException($"Requirement {id} has no declared validation method or valid waiver.");
                    }
                    continue;
                }

                foreach (var target in applicability.Requirements[id]
                    .OrderBy(static target => target, StringComparer.Ordinal))
                {
                    if (!rows.Any(entry => entry.Method != ValidationMethod.Missing &&
                        entry.ValidationTargets.Contains(target, StringComparer.Ordinal)))
                    {
                        missingCombinations.Add((id, target));
                    }
                }
            }

            if (missingCombinations.Count > 0)
            {
                var combinations = string.Join(", ", missingCombinations
                    .Select(static combination => $"{combination.RequirementId} ({combination.Target})"));
                throw new InvalidDataException(
                    $"Missing declared validation method or valid waiver for applicable requirement/target combination(s): {combinations}.");
            }
        }

        return entries.AsReadOnly();
    }

    private static ValidationGap ParseRow(string[] cells, string root, ReadOnlyStringSet active,
        ReadOnlyStringSet annotated, TargetApplicability? applicability,
        ReadOnlyStringSet? configuredTargets,
        HashSet<(string RequirementId, string Target)>? sourceLinks, bool allowMissing, CalendarDate today)
    {
        var (id, methodText, evidence, owner) = (cells[0], cells[1], cells[2], cells[3]);
        var prerequisites = cells[applicability is null ? 4 : 5];
        var details = cells[applicability is null ? 5 : 6];
        if (!active.Contains(id))
        {
            throw new InvalidDataException($"Unknown or planned requirement ID in validation gaps ledger: {id}.");
        }
        var targets = Array.Empty<string>();
        if (applicability is not null)
        {
            if (!applicability.Requirements.TryGetValue(id, out var applicable))
            {
                throw new InvalidDataException($"Requirement {id} has no validation target applicability.");
            }
            targets = string.IsNullOrWhiteSpace(cells[4])
                ? applicable.OrderBy(static target => target, StringComparer.Ordinal).ToArray()
                : cells[4].Split(',').Select(static item => item.Trim().Trim('`')).ToArray();
            if (targets.Length == 0 || targets.Distinct(StringComparer.Ordinal).Count() != targets.Length)
            {
                throw new InvalidDataException($"Validation method for {id} has an empty or duplicate target list.");
            }
            foreach (var target in targets)
            {
                if (!ValidationTargets.IsValidId(target) || configuredTargets is null ||
                    !configuredTargets.Contains(target))
                {
                    var accepted = configuredTargets is null
                        ? "none (validation target catalog is unavailable)"
                        : string.Join(", ", configuredTargets.OrderBy(static target => target, StringComparer.Ordinal));
                    throw new InvalidDataException(
                        $"Validation method for {id} uses unknown validation target '{target}'. " +
                        $"Accepted target IDs from docs/validation-targets.md: {accepted}.");
                }
                if (!applicable.Contains(target))
                {
                    throw new InvalidDataException(
                        $"Validation target '{target}' is known but not applicable to {id}. " +
                        $"Applicable target IDs: {string.Join(", ", applicable.OrderBy(static target => target, StringComparer.Ordinal))}.");
                }
            }
            Array.Sort(targets, StringComparer.Ordinal);
        }

        var normalizedMethod = methodText.ToLowerInvariant();
        var method = normalizedMethod switch
        {
            "missing" => ValidationMethod.Missing,
            "manual" => ValidationMethod.Manual,
            "portable automated" => ValidationMethod.PortableAutomated,
            "environment-gated automated" => ValidationMethod.EnvironmentGatedAutomated,
            "waived" => ValidationMethod.Waived,
            _ => throw new InvalidDataException(
                $"Unknown validation method '{methodText}' for {id}. Accepted methods: " +
                string.Join(", ", ValidationMethodLabels) + ".")
        };
        if (string.IsNullOrWhiteSpace(owner))
        {
            throw new InvalidDataException($"Validation method for {id} requires an owner.");
        }

        if (method == ValidationMethod.Waived)
        {
            var match = Waiver.Match(details);
            if (!match.Success || string.IsNullOrWhiteSpace(match.Groups["approver"].Value) ||
                string.IsNullOrWhiteSpace(match.Groups["reason"].Value) ||
                !CalendarDate.TryParseExact(match.Groups["expiry"].Value, "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var expiry) || IsExpired(expiry, today))
            {
                throw new InvalidDataException($"Waiver for {id} requires an approver, reason and unexpired ISO expiry.");
            }
        }
        else if (method == ValidationMethod.Missing)
        {
            if (string.IsNullOrWhiteSpace(details))
            {
                throw new InvalidDataException($"Missing validation for {id} requires gap details.");
            }
        }
        else
        {
            if (method == ValidationMethod.EnvironmentGatedAutomated &&
                string.IsNullOrWhiteSpace(prerequisites))
            {
                throw new InvalidDataException($"Environment-gated validation for {id} requires prerequisites.");
            }

            // Source annotations establish coverage, not an outcome; only alternative methods need a local procedure.
            if (sourceLinks is null ? !annotated.Contains(id) :
                targets.Any(target => !sourceLinks.Contains((id, target))))
            {
                ValidateProcedure(root, evidence, id, method == ValidationMethod.PortableAutomated);
            }
        }

        return new ValidationGap(id, method, evidence, owner, prerequisites, details) { ValidationTargets = targets };
    }

    private static void ValidateProcedure(string root, string evidence, string id, bool requireNonCSharp)
    {
        var value = evidence.Trim();
        if (value.Length > 2 && value[0] == '`' && value[value.Length - 1] == '`')
        {
            value = value.Substring(1, value.Length - 2);
        }
        else if (value.Length > 0 && value[0] == '[')
        {
            var match = Regex.Match(value, @"^\[[^\]]+\]\(([^()\s]+)\)$");
            if (!match.Success)
            {
                throw new InvalidDataException($"Validation procedure for {id} must be a local file link.");
            }

            value = match.Groups[1].Value;
        }

        var segments = value.Split('/');
        if (value.Length == 0 || value.Contains('\\') || value.Contains(':') || value.Contains('%') ||
            value.Contains('#') || value.Contains('?') || Path.IsPathRooted(value) ||
            segments.Any(segment => segment is "" or "." or "..") ||
            requireNonCSharp && !new[] { ".sh", ".py", ".js", ".mjs", ".ps1", ".rb", ".go" }
                .Contains(Path.GetExtension(value), StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Validation procedure for {id} must be a safe repository-local file of the expected kind.");
        }

        var current = Path.GetFullPath(root);
        if (!Directory.Exists(current) || IsLink(current))
        {
            throw new InvalidDataException("Repository root is missing or linked.");
        }

        foreach (var segment in segments.Take(segments.Length - 1))
        {
            current = Path.Combine(current, segment);
            if (!Directory.Exists(current) || IsLink(current))
            {
                throw new InvalidDataException($"Validation procedure for {id} has a missing or linked directory.");
            }
        }

        current = Path.Combine(current, segments[segments.Length - 1]);
        if (!File.Exists(current) || IsLink(current))
        {
            throw new InvalidDataException($"Validation procedure for {id} is missing or linked.");
        }
    }

    private static string[]? Cells(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0 || trimmed[0] != '|' || trimmed[trimmed.Length - 1] != '|')
        {
            return null;
        }

        var cells = new List<string>();
        var start = 1;
        var code = false;
        for (var index = 1; index < trimmed.Length; index++)
        {
            if (trimmed[index] == '`' && (index == 0 || trimmed[index - 1] != '\\'))
            {
                code = !code;
            }
            else if (trimmed[index] == '|' && !code && trimmed[index - 1] != '\\')
            {
                cells.Add(trimmed.Substring(start, index - start).Trim());
                start = index + 1;
            }
        }

        return code || start != trimmed.Length ? null : cells.ToArray();
    }

    private static bool IsLink(string path) =>
        (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;

    private static CalendarDate CurrentDate()
    {
#if NETSTANDARD2_0
        return DateTime.UtcNow.Date;
#else
        return DateOnly.FromDateTime(DateTime.UtcNow);
#endif
    }

    private static bool IsExpired(CalendarDate expiry, CalendarDate today)
    {
#if NETSTANDARD2_0
        return expiry.Date < today.Date;
#else
        return expiry < today;
#endif
    }
}
