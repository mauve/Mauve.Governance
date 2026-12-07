using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mauve.Governance.Requirements;

namespace Mauve.Governance.Tool;

internal sealed record ProcedureObservation(string Id, string Requirement, string ValidationTarget,
    string Procedure, string Timestamp, string Artifact, string Outcome, string? Producer);
internal sealed record ProcedureEvidence(int SchemaVersion, ProcedureObservation[] Observations);

internal static class AutomatedProcedures
{
    private const int MaximumEvidenceBytes = 16 * 1024 * 1024;
    private const int MaximumObservations = 100_000;

    internal static string[] Paths(ValidationGap gap)
    {
        var value = gap.EvidenceOrProcedure.Trim();
        var candidates = value.Split(',').Select(part =>
        {
            part = part.Trim();
            if (part.Length > 2 && part.StartsWith('`') && part.EndsWith('`')) return part[1..^1];
            var link = Regex.Match(part, @"^\[[^\]]+\]\(([^()\s]+)\)$");
            return link.Success ? link.Groups[1].Value : part;
        });
        var result = new List<string>();
        foreach (var candidate in candidates)
        {
            var extension = Path.GetExtension(candidate);
            var looksLikeProcedure = !extension.Equals(".cs", StringComparison.OrdinalIgnoreCase) &&
                (candidate.Contains('/') ||
                 new[] { ".sh", ".py", ".js", ".mjs", ".ps1", ".rb", ".go" }
                    .Contains(extension, StringComparer.OrdinalIgnoreCase));
            if (!looksLikeProcedure) continue;
            if (!IsProcedurePath(candidate))
                throw new InvalidDataException("Automated procedure path is not a normalized repository-relative path.");
            result.Add(candidate);
        }
        return result.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }

    internal static bool IsProcedurePath(string value, bool allowWhitespace = false)
    {
        return value.Length <= 4096 && !Path.IsPathRooted(value) &&
            !value.Contains('\\') && !value.Contains(':') && !value.Contains('%') &&
            !value.Contains('#') && !value.Contains('?') &&
            value.Split('/').All(segment => segment is not ("" or "." or "..") &&
                (allowWhitespace || !segment.Any(char.IsWhiteSpace)));
    }

    internal static ProcedureObservation[] Read(string path, JsonSerializerOptions options)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > MaximumEvidenceBytes) throw new InvalidDataException("Procedure evidence exceeds the size limit.");
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 32 });
        RejectDuplicates(document.RootElement);
        var evidence = document.RootElement.Deserialize<ProcedureEvidence>(options)
            ?? throw new InvalidDataException("Procedure evidence is empty.");
        if (evidence.SchemaVersion != 1 || evidence.Observations is null ||
            evidence.Observations.Length > MaximumObservations)
            throw new InvalidDataException("Procedure evidence schema is invalid.");

        foreach (var item in evidence.Observations)
        {
            if (item is null || new[] { item.Id, item.Requirement, item.ValidationTarget, item.Procedure,
                    item.Timestamp, item.Artifact }.Any(value => string.IsNullOrWhiteSpace(value) || value.Length > 4096) ||
                item.Producer?.Length > 4096 || !ValidationTargets.IsValidId(item.ValidationTarget) ||
                !IsProcedurePath(item.Procedure) ||
                item.Outcome is not ("Passed" or "Failed" or "Skipped" or "NotExecuted" or "Unavailable" or "Other") ||
                !DateTimeOffset.TryParse(item.Timestamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
                !(item.Timestamp.EndsWith('Z') || Regex.IsMatch(item.Timestamp, @"[+-]\d\d:\d\d$")))
                throw new InvalidDataException("Automated procedure observation has invalid or incomplete provenance.");
        }
        return evidence.Observations;
    }

    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Procedure evidence contains duplicate JSON fields.");
                RejectDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in element.EnumerateArray()) RejectDuplicates(child);
        }
    }
}
