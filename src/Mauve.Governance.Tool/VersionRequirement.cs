using System.Diagnostics.CodeAnalysis;

namespace Mauve.Governance.Tool;

internal enum VersionComparisonOperator
{
    Equal,
    NotEqual,
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual
}

internal sealed class VersionRequirement
{
    private readonly record struct Comparison(VersionComparisonOperator Operator, Version Version);
    private readonly Comparison[] _comparisons;

    private VersionRequirement(Comparison[] comparisons) => _comparisons = comparisons;

    internal static bool TryParse(string text, [NotNullWhen(true)] out VersionRequirement? requirement)
    {
        requirement = null;
        var comparisons = new List<Comparison>();
        foreach (var raw in text.Split(','))
        {
            var part = raw.Trim();
            var operatorLength = part.StartsWith(">=", StringComparison.Ordinal) || part.StartsWith("<=", StringComparison.Ordinal) ||
                part.StartsWith("!=", StringComparison.Ordinal) ? 2 :
                part.StartsWith('>') || part.StartsWith('<') || part.StartsWith('!') || part.StartsWith('=') ? 1 : 0;
            var op = part[..operatorLength] switch
            {
                ">=" => VersionComparisonOperator.GreaterThanOrEqual,
                "<=" => VersionComparisonOperator.LessThanOrEqual,
                ">" => VersionComparisonOperator.GreaterThan,
                "<" => VersionComparisonOperator.LessThan,
                "!" or "!=" => VersionComparisonOperator.NotEqual,
                _ => VersionComparisonOperator.Equal
            };
            var versionText = part[operatorLength..];
            if (!Version.TryParse(versionText, out var expected) || expected.Build < 0 ||
                expected.Revision >= 0 || expected.ToString() != versionText)
            {
                return false;
            }
            comparisons.Add(new(op, expected));
        }

        requirement = new([.. comparisons]);
        return true;
    }

    internal bool IsSatisfiedBy(Version current) => _comparisons.All(item =>
    {
        var comparison = current.CompareTo(item.Version);
        return item.Operator switch
        {
            VersionComparisonOperator.GreaterThanOrEqual => comparison >= 0,
            VersionComparisonOperator.LessThanOrEqual => comparison <= 0,
            VersionComparisonOperator.GreaterThan => comparison > 0,
            VersionComparisonOperator.LessThan => comparison < 0,
            VersionComparisonOperator.NotEqual => comparison != 0,
            VersionComparisonOperator.Equal => comparison == 0,
            _ => throw new InvalidOperationException("Unknown version comparison operator.")
        };
    });
}
