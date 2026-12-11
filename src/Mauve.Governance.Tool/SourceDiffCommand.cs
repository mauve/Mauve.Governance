using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;
using Mauve.Cli.Declarations;
using Mauve.Governance.Requirements;

namespace Mauve.Governance.Tool;

[CliCommand("diff", Description = "Compare source-only test declaration indexes as Markdown.")]
internal sealed partial class SourceDiffCommand
{
    [CliArgument("base", Description = "Path to the base source-only JSON index.")]
    public string Base { get; init; } = "";

    [CliArgument("head", Description = "Path to the head source-only JSON index.")]
    public string Head { get; init; } = "";

    [CliOption("base-root", Description = "Base repository containing feature titles.")]
    public string? BaseRoot { get; init; }

    [CliOption("head-root", Description = "Head repository containing feature titles.")]
    public string? HeadRoot { get; init; }

    [CliHandler]
    internal int ExecuteCommand() =>
        string.IsNullOrWhiteSpace(Base) || string.IsNullOrWhiteSpace(Head)
            ? CommandErrors.Usage("Require base and head source-only JSON indexes.")
            : CommandErrors.Execute(() => Run(Base, Head, BaseRoot, HeadRoot));

    private static int Run(string basePath, string headPath, string? baseRoot, string? headRoot)
    {
        var before = ReadTests(basePath);
        var after = ReadTests(headPath);
        var baseTitles = baseRoot is null ? null : Mauve.Governance.Requirements.RequirementDocuments.GetTitles(baseRoot);
        var headTitles = headRoot is null ? null : Mauve.Governance.Requirements.RequirementDocuments.GetTitles(headRoot);
        var added = after.Keys.Except(before.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var removed = before.Keys.Except(after.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var modified = before.Keys.Intersect(after.Keys, StringComparer.Ordinal)
            .Where(id => before[id] != after[id]).Order(StringComparer.Ordinal).ToArray();
        var changes = new List<Change>();
        foreach (var id in added)
        {
            changes.AddRange(Memberships(after[id]).Select(pair => new Change(pair, id, "Added", null, after[id])));
        }
        foreach (var id in removed)
        {
            changes.AddRange(Memberships(before[id]).Select(pair => new Change(pair, id, "Removed", before[id], null)));
        }
        foreach (var id in modified)
        {
            var oldGroups = Memberships(before[id]);
            var newGroups = Memberships(after[id]);
            changes.AddRange(oldGroups.Except(newGroups).Select(pair =>
                new Change(pair, id, "Removed", before[id], null)));
            changes.AddRange(newGroups.Except(oldGroups).Select(pair =>
                new Change(pair, id, "Added", null, after[id])));
            changes.AddRange(oldGroups.Intersect(newGroups).Select(pair =>
                new Change(pair, id, "Modified", before[id], after[id])));
        }

        var output = new StringBuilder();
        output.AppendLine("## Source declaration changes")
            .AppendLine()
            .AppendLine("Source-only declarations; not test-run evidence.");
        if (changes.Count != 0)
        {
            output.AppendLine().AppendLine("Counts describe test links: a moved link is removed from its old " +
                "requirement and added to its new one; tests may link to multiple requirements.");
        }
        WriteFeatures(output, changes, baseTitles, headTitles);
        output.AppendLine()
            .AppendLine("## Summary")
            .AppendLine()
            .AppendLine($"Added: {added.Length}; removed: {removed.Length}; modified: {modified.Length}.");
        if (added.Length + removed.Length + modified.Length == 0)
        {
            output.AppendLine().AppendLine("No source test declaration changes.");
        }
        Console.Write(output.ToString());
        return 0;
    }

    private static HashSet<(string Feature, string Requirement)> Memberships(SourceTest test)
    {
        var links = JsonSerializer.Deserialize<SourceRequirementLink[]>(test.RequirementLinks)!;
        var memberships = links.Select(link => (link.Feature, link.Requirement)).ToHashSet();
        var requirements = JsonSerializer.Deserialize<string[]>(test.Requirements)!;
        var features = JsonSerializer.Deserialize<string[]>(test.Features)!;
        if (features.Length == 0 && test.Feature is not null)
            features = [test.Feature];

        if (links.Length != 0)
        {
            foreach (var feature in features)
            {
                if (!memberships.Any(membership => membership.Feature == feature))
                    memberships.Add((feature, ""));
            }
        }
        else if (requirements.Length != 0)
        {
            var owner = test.Feature ?? features.FirstOrDefault() ?? "";
            foreach (var requirement in requirements)
                memberships.Add((owner, requirement));
            foreach (var feature in features)
            {
                if (!memberships.Any(membership => membership.Feature == feature))
                    memberships.Add((feature, ""));
            }
        }
        else if (features.Length != 0)
        {
            foreach (var feature in features)
                memberships.Add((feature, ""));
        }
        else
        {
            memberships.Add((test.Feature ?? "", ""));
        }
        return memberships;
    }

    private static void WriteFeatures(StringBuilder output, List<Change> changes,
        FeatureDocumentTitles? baseTitles, FeatureDocumentTitles? headTitles)
    {
        foreach (var feature in changes.GroupBy(change => change.Group.Feature, StringComparer.Ordinal)
                     .OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            var featureName = feature.Key.Length == 0 ? "No feature" : feature.Key;
            var featureTitle = feature.Key.Length == 0 ? "" : Title(feature.Key, baseTitles?.Features, headTitles?.Features);
            output.AppendLine().Append("### Feature: ").Append(Escape(featureName));
            if (featureTitle.Length != 0)
            {
                output.Append(' ').Append(Escape(featureTitle));
            }
            output.AppendLine().AppendLine()
                .AppendLine("| Requirement | Title | Added | Removed | Modified |")
                .AppendLine("| --- | --- | ---: | ---: | ---: |");
            var requirements = feature.GroupBy(change => change.Group.Requirement, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal).ToArray();
            foreach (var requirement in requirements)
            {
                var name = requirement.Key.Length == 0 ? "No requirement" : requirement.Key;
                var title = requirement.Key.Length == 0 ? "" : Title(requirement.Key, baseTitles?.Requirements, headTitles?.Requirements);
                output.Append("| ").Append(Escape(name)).Append(" | ").Append(Escape(title))
                    .Append(" | ").Append(requirement.Count(change => change.Kind == "Added"))
                    .Append(" | ").Append(requirement.Count(change => change.Kind == "Removed"))
                    .Append(" | ").Append(requirement.Count(change => change.Kind == "Modified"))
                    .AppendLine(" |");
            }
            foreach (var requirement in requirements)
            {
                var name = requirement.Key.Length == 0 ? "No requirement" : requirement.Key;
                output.AppendLine().Append("#### ").AppendLine(Escape(name)).AppendLine();
                foreach (var change in requirement.OrderBy(change => change.Kind, StringComparer.Ordinal)
                             .ThenBy(change => change.Id, StringComparer.Ordinal))
                {
                    output.Append("- **").Append(change.Kind).Append(":** ").AppendLine(Code(change.Id));
                    if (change.Before is not null && change.After is not null)
                    {
                        WriteChanges(output, change.Before, change.After);
                    }
                    else
                    {
                        WriteDetails(output, change.After ?? change.Before!);
                    }
                }
            }
        }
    }

    private static string Title(string id, IReadOnlyDictionary<string, string?>? before,
        IReadOnlyDictionary<string, string?>? after) =>
        after is not null && after.TryGetValue(id, out var current) ? current ?? "(title unavailable)" :
        before is not null && before.TryGetValue(id, out var previous) ? previous ?? "(title unavailable)" :
        "(title unavailable)";

    private static string Escape(string value)
    {
        var text = HtmlEncoder.Default.Encode(value.Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal));
        foreach (var character in "\\`*_[]|")
        {
            text = text.Replace(character.ToString(), "\\" + character, StringComparison.Ordinal);
        }
        return text;
    }

    private static Dictionary<string, SourceTest> ReadTests(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > 64 * 1024 * 1024)
        {
            throw new InvalidDataException($"Source index is too large: {path}");
        }
        using var document = JsonDocument.Parse(stream);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schemaVersion", out var version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var schema) ||
            schema is not (2 or 3) ||
            !root.TryGetProperty("tests", out var tests) || tests.ValueKind != JsonValueKind.Array ||
            !root.TryGetProperty("diagnostics", out var diagnostics) ||
            diagnostics.ValueKind != JsonValueKind.Array || diagnostics.GetArrayLength() != 0)
        {
            throw new InvalidDataException($"Invalid or unsupported source index: {path}");
        }

        var result = new Dictionary<string, SourceTest>(StringComparer.Ordinal);
        foreach (var test in tests.EnumerateArray())
        {
            if (test.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException($"Invalid test declaration in source index: {path}");
            }
            var id = RequiredString(test, "id", path);
            var featureIds = JsonSerializer.Serialize(OptionalStringArray(test, "features", path));
            var requirementLinks = JsonSerializer.Serialize(ReadRequirementLinks(test, path));
            var value = new SourceTest(
                RequiredString(test, "framework", path), RequiredString(test, "path", path),
                OptionalString(test, "feature", path), JsonSerializer.Serialize(StringArray(test, "requirements", path)),
                Cases(test, path), JsonSerializer.Serialize(StringArray(test, "validationTargets", path)),
                featureIds, requirementLinks);
            if (!result.TryAdd(id, value))
            {
                throw new InvalidDataException($"Duplicate test identity in source index: {id}");
            }
        }
        return result;
    }

    private static string RequiredString(JsonElement item, string name, string path, bool allowEmpty = false)
    {
        if (!item.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String ||
            !allowEmpty && string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw new InvalidDataException($"Invalid '{name}' in source index: {path}");
        }
        return value.GetString()!;
    }

    private static string? OptionalString(JsonElement item, string name, string path)
    {
        if (!item.TryGetProperty(name, out var value) ||
            value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
        {
            throw new InvalidDataException($"Invalid '{name}' in source index: {path}");
        }
        return value.ValueKind == JsonValueKind.Null ? null : value.GetString();
    }

    private static string[] StringArray(JsonElement item, string name, string path)
    {
        if (!item.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array ||
            array.EnumerateArray().Any(value => value.ValueKind != JsonValueKind.String))
        {
            throw new InvalidDataException($"Invalid '{name}' in source index: {path}");
        }
        return array.EnumerateArray().Select(value => value.GetString()!).ToArray();
    }

    private static string[] OptionalStringArray(JsonElement item, string name, string path) =>
        !item.TryGetProperty(name, out _) ? [] : StringArray(item, name, path);

    private static SourceRequirementLink[] ReadRequirementLinks(JsonElement item, string path)
    {
        if (!item.TryGetProperty("requirementLinks", out var array))
        {
            return [];
        }
        if (array.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"Invalid 'requirementLinks' in source index: {path}");
        }
        return array.EnumerateArray().Select(value =>
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException($"Invalid requirement link in source index: {path}");
            }
            return new SourceRequirementLink(RequiredString(value, "feature", path),
                RequiredString(value, "requirement", path));
        }).ToArray();
    }

    private static string Cases(JsonElement item, string path)
    {
        if (!item.TryGetProperty("cases", out var cases) || cases.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"Invalid 'cases' in source index: {path}");
        }
        var normalized = new List<object>();
        foreach (var value in cases.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                throw new InvalidDataException($"Invalid case in source index: {path}");
            }
            normalized.Add(new
            {
                id = RequiredString(value, "id", path),
                kind = RequiredString(value, "kind", path),
                attribute = RequiredString(value, "attribute", path, allowEmpty: true),
                arguments = StringArray(value, "arguments", path)
            });
        }
        return JsonSerializer.Serialize(normalized);
    }

    private static void WriteDetails(StringBuilder output, SourceTest test)
    {
        foreach (var (name, value) in test.Fields())
        {
            output.Append("  - ").Append(name).Append(": ").AppendLine(Code(value));
        }
    }

    private static void WriteChanges(StringBuilder output, SourceTest before, SourceTest after)
    {
        foreach (var (oldField, newField) in before.Fields().Zip(after.Fields()))
        {
            if (oldField.Value != newField.Value)
            {
                output.Append("  - ").Append(oldField.Name).Append(": ")
                    .Append(Code(oldField.Value)).Append(" -> ").AppendLine(Code(newField.Value));
            }
        }
    }

    private static string Code(string value)
    {
        value = value.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
        var longest = 0;
        var consecutive = 0;
        foreach (var character in value)
        {
            consecutive = character == '`' ? consecutive + 1 : 0;
            longest = Math.Max(longest, consecutive);
        }
        var delimiter = new string('`', longest + 1);
        return $"{delimiter} {value} {delimiter}";
    }

    private sealed record Change((string Feature, string Requirement) Group, string Id, string Kind,
        SourceTest? Before, SourceTest? After);

    private sealed record SourceTest(string Framework, string Path, string? Feature,
        string Requirements, string Cases, string ValidationTargets, string Features,
        string RequirementLinks)
    {
        internal (string Name, string Value)[] Fields() =>
        [
            ("Framework", Framework), ("Path", Path), ("Feature", JsonSerializer.Serialize(Feature)),
            ("Features", JsonSerializer.Serialize(Features)), ("Requirements", Requirements),
            ("Requirement links", JsonSerializer.Serialize(RequirementLinks)),
            ("Cases", Cases), ("Validation targets", ValidationTargets)
        ];
    }

    private sealed record SourceRequirementLink(string Feature, string Requirement);
}
