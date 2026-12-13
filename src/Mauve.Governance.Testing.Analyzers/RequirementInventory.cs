using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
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
            ParsedDocument document;
            try
            {
                document = RequirementDocumentSyntax.Read(source);
            }
            catch (InvalidDataException exception)
            {
                return new RequirementInventory(available, requirements, $"invalid document '{file.Path}': {exception.Message}");
            }

            if (!Path.GetFileName(file.Path).StartsWith(document.FeatureId + "-", StringComparison.Ordinal))
            {
                return new RequirementInventory(available, requirements, $"invalid feature identity in '{file.Path}'");
            }
            foreach (var declaration in document.Requirements)
            {
                if (requirements.ContainsKey(declaration.Id))
                {
                    return new RequirementInventory(available, requirements, $"invalid or duplicate requirement '{declaration.Id}' in '{file.Path}'");
                }
                requirements.Add(declaration.Id, declaration.Title);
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
