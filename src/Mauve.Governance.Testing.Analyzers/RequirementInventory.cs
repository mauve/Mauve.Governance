using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Markdig.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Mauve.Governance.Requirements;

namespace Mauve.Governance.Testing.Analyzers;

internal sealed class RequirementInventory
{
    private RequirementInventory(bool available, Dictionary<string, string> requirements, string? error)
    {
        IsAvailable = available;
        Requirements = requirements;
        Error = error;
    }

    internal bool IsAvailable { get; }
    internal Dictionary<string, string> Requirements { get; }
    internal string? Error { get; }

    internal static RequirementInventory Create(AnalyzerOptions options, CancellationToken cancellationToken)
    {
        var files = options.AdditionalFiles.Where(file => IsFeatureDocument(file.Path))
            .GroupBy(file => file.Path, StringComparer.Ordinal).Select(group => group.First()).ToArray();
        options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(
            "build_property.MauveGovernanceRequirementInventoryAvailable", out var enabled);
        var available = files.Length != 0 || string.Equals(enabled, "true", StringComparison.OrdinalIgnoreCase);
        var requirements = new Dictionary<string, string>(StringComparer.Ordinal);
        if (files.Length > 4096)
        {
            return new RequirementInventory(available, requirements, "too many feature documents");
        }
        var totalBytes = 0;
        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var text = file.GetText(cancellationToken);
            if (text is null || text.Length > 1024 * 1024)
            {
                return new RequirementInventory(available, requirements, $"cannot read '{file.Path}' or document exceeds the limit");
            }

            var source = text.ToString();
            var bytes = Encoding.UTF8.GetByteCount(source);
            if (bytes > 1024 * 1024 || bytes > 32 * 1024 * 1024 - totalBytes)
            {
                return new RequirementInventory(available, requirements, $"document inventory exceeds the size limit at '{file.Path}'");
            }
            totalBytes += bytes;
            var lines = text.Lines;
            var heading = lines.Count == 0 ? "" : lines[0].ToString();
            if (!RequirementDocument.TryGetFeatureId(heading, out var feature))
            {
                return new RequirementInventory(available, requirements, $"invalid feature heading in '{file.Path}'");
            }
            if (!RequirementDocument.IsValidIdentifier(feature, "FEAT-", int.MaxValue) ||
                !Path.GetFileName(file.Path).StartsWith(feature + "-", StringComparison.Ordinal))
            {
                return new RequirementInventory(available, requirements, $"invalid feature identity in '{file.Path}'");
            }

            var blocks = RequirementDocument.Parse(source);
            if (!RequirementDocument.HasLeadingFeatureHeading(blocks))
            {
                return new RequirementInventory(available, requirements, $"invalid feature heading in '{file.Path}'");
            }
            foreach (var block in blocks.OfType<HeadingBlock>().Where(block => block.Level == 3))
            {
                var sourceLine = text.Lines.GetLineFromPosition(block.Span.Start);
                var line = sourceLine.ToString().Substring(block.Span.Start - sourceLine.Start);
                if (!RequirementDocument.TryGetRequirement(RequirementDocument.HeadingLineText(line, 3),
                        out var id, out var title)) continue;
                if (!RequirementDocument.IsValidIdentifier(id, feature + "-", int.MaxValue) || requirements.ContainsKey(id))
                {
                    return new RequirementInventory(available, requirements, $"invalid or duplicate requirement '{id}' in '{file.Path}'");
                }
                requirements.Add(id, title);
            }
        }

        return new RequirementInventory(available, requirements, null);
    }

    private static bool IsFeatureDocument(string path)
    {
        var normalized = path.Replace('\\', '/');
        var marker = "/docs/Requirements/";
        var start = normalized.LastIndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
        {
            return false;
        }
        var relative = normalized.Substring(start + marker.Length);
        if (relative.StartsWith("Planned/", StringComparison.Ordinal))
        {
            relative = relative.Substring("Planned/".Length);
        }
        return relative.StartsWith("FEAT-", StringComparison.Ordinal) &&
            relative.EndsWith(".md", StringComparison.Ordinal) && relative.IndexOf('/') < 0;
    }
}
