using System.Text;

namespace Mauve.Governance.Tool;

internal static class CustomizationRules
{
    internal static string BasePath(string path) => ".mauve-governance/customizations/" + path + ".base";

    internal static string ReadText(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 1024 * 1024)
        {
            throw new InvalidDataException($"Missing or oversized customization input '{path}'.");
        }
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > 1024 * 1024)
            {
                throw new InvalidDataException($"Customization input '{path}' is too large.");
            }
            var bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1)
            {
                throw new InvalidDataException($"Customization input '{path}' changed while reading.");
            }
            var text = new UTF8Encoding(false, true).GetString(bytes);
            if (text.Contains('\0'))
            {
                throw new InvalidDataException($"Customization input '{path}' contains binary data.");
            }
            return text;
        }
        catch (DecoderFallbackException exception)
        {
            throw new InvalidDataException($"Customization input '{path}' is not UTF-8.", exception);
        }
    }

    internal static void Validate(string path, string content, string upstream)
    {
        if (Encoding.UTF8.GetByteCount(content) > 1024 * 1024)
        {
            throw new InvalidDataException($"Customized target '{path}' is too large.");
        }
        if (content.Contains("<<<<<<<", StringComparison.Ordinal) || content.Contains(">>>>>>>", StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Unresolved conflict markers in '{path}'.");
        }
        if (path == ".editorconfig")
        {
            var actual = Settings(content);
            var required = Settings(upstream)
                .Where(pair => pair.Key == ("", "root") || IsGovernanceSeverity(pair.Key.Property));
            if (required.Any(pair => !actual.TryGetValue(pair.Key, out var value) ||
                !value.Equals(pair.Value, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException("Customized .editorconfig must preserve root=true and required Governance severities.");
            }
            ValidateConfiguration(path, content);
        }
        if (path == "style-guide.md")
        {
            var start = upstream.IndexOf("This guide describes", StringComparison.Ordinal);
            var end = start < 0 ? -1 : upstream.IndexOf("\n## ", start, StringComparison.Ordinal);
            if (start < 0 || end < 0 || !content.Contains(upstream[start..end], StringComparison.Ordinal))
            {
                throw new InvalidDataException("Customized style-guide.md must retain its policy-authority boundary.");
            }
        }
    }

    private static Dictionary<(string Section, string Property), string> Settings(string content)
    {
        var result = new Dictionary<(string Section, string Property), string>();
        var section = "";
        foreach (var raw in ConfigurationLines(content))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }
            if (line.StartsWith('['))
            {
                section = line;
                continue;
            }
            var pair = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (pair.Length == 2)
            {
                result[(section, pair[0].ToLowerInvariant())] = pair[1];
            }
        }
        return result;
    }

    internal static void ValidateConfiguration(string path, string content)
    {
        foreach (var raw in ConfigurationLines(content))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] is '#' or ';')
            {
                continue;
            }
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2)
            {
                continue;
            }
            var key = parts[0];
            var value = parts[1];
            if (IsGovernanceSeverity(key) && !value.Equals("error", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"'{path}' weakens required Governance diagnostic severity: {key}.");
            }
        }
    }

    private static string[] ConfigurationLines(string content) =>
        (content.StartsWith('\uFEFF') ? content[1..] : content).Split('\n');

    private static bool IsGovernanceSeverity(string property) =>
        property.EndsWith(".severity", StringComparison.OrdinalIgnoreCase) &&
        (property.StartsWith("dotnet_diagnostic.MGTEST", StringComparison.OrdinalIgnoreCase) ||
         property.StartsWith("dotnet_diagnostic.MGLOG", StringComparison.OrdinalIgnoreCase));

    internal static void ValidateCompanions(string root)
    {
        var remaining = 100_000;
        Scan(root, root, ref remaining, 0);
    }

    private static void Scan(string root, string directory, ref int remaining, int depth)
    {
        if (depth > 64)
        {
            throw new InvalidDataException("Configuration scan exceeds the directory depth limit.");
        }
        foreach (var path in Directory.EnumerateFileSystemEntries(directory))
        {
            if (--remaining < 0)
            {
                throw new InvalidDataException("Configuration scan exceeds the entry limit.");
            }
            var name = Path.GetFileName(path);
            if (name is ".git" or "bin" or "obj" or "artifacts" or ".mauve-governance" or "node_modules")
            {
                continue;
            }
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
            {
                if (name is ".editorconfig" or ".globalconfig" || (attributes & FileAttributes.Directory) != 0)
                {
                    throw new InvalidDataException("Configuration scanning cannot follow links: " + Path.GetRelativePath(root, path));
                }
                continue;
            }
            if ((attributes & FileAttributes.Directory) != 0)
            {
                Scan(root, path, ref remaining, depth + 1);
            }
            else if (name is ".editorconfig" or ".globalconfig")
            {
                ValidateConfiguration(Path.GetRelativePath(root, path), ReadText(path));
            }
        }
    }
}
