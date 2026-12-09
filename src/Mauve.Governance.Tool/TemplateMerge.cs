namespace Mauve.Governance.Tool;

internal static class TemplateMerge
{
    private sealed record Edit(int Start, int End, string[] Lines);

    internal static string? Merge(string baseline, string local, string upstream)
    {
        if (local == baseline || local == upstream)
        {
            return upstream;
        }
        if (upstream == baseline)
        {
            return local;
        }
        var original = Lines(baseline);
        var left = Changes(original, Lines(local));
        var right = Changes(original, Lines(upstream));
        if (left is null || right is null)
        {
            return null;
        }
        foreach (var a in left)
        {
            foreach (var b in right)
            {
                if (a.Start == b.Start && a.End == b.End && a.Lines.SequenceEqual(b.Lines))
                {
                    continue;
                }
                // Boundary insertions are conservative conflicts rather than ordering guesses.
                if (a.Start <= b.End && b.Start <= a.End &&
                    (a.Start == a.End || b.Start == b.End || a.Start < b.End && b.Start < a.End))
                {
                    return null;
                }
            }
        }
        var edits = left.Concat(right).OrderBy(edit => edit.Start).ThenBy(edit => edit.End).ToArray();
        var result = new System.Text.StringBuilder();
        var position = 0;
        Edit? previous = null;
        foreach (var edit in edits)
        {
            if (previous is not null && previous.Start == edit.Start && previous.End == edit.End &&
                previous.Lines.SequenceEqual(edit.Lines))
            {
                continue;
            }
            result.Append(string.Concat(original[position..edit.Start]));
            result.Append(string.Concat(edit.Lines));
            position = edit.End;
            previous = edit;
        }
        return result.Append(string.Concat(original[position..])).ToString();
    }

    private static string[] Lines(string text)
    {
        var result = new List<string>();
        var start = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '\n')
            {
                result.Add(text[start..(index + 1)]);
                start = index + 1;
            }
        }
        if (start < text.Length)
        {
            result.Add(text[start..]);
        }
        return result.ToArray();
    }

    private static List<Edit>? Changes(string[] original, string[] changed)
    {
        if ((long)(original.Length + 1) * (changed.Length + 1) > 4_000_000)
        {
            return null;
        }
        var lengths = new int[original.Length + 1, changed.Length + 1];
        for (var i = original.Length - 1; i >= 0; i--)
        {
            for (var j = changed.Length - 1; j >= 0; j--)
            {
                lengths[i, j] = original[i] == changed[j] ? lengths[i + 1, j + 1] + 1 :
                    Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }
        var result = new List<Edit>();
        var x = 0;
        var y = 0;
        while (x < original.Length || y < changed.Length)
        {
            if (x < original.Length && y < changed.Length && original[x] == changed[y])
            {
                x++;
                y++;
                continue;
            }
            var start = x;
            var replacement = new List<string>();
            while (x < original.Length || y < changed.Length)
            {
                if (x < original.Length && y < changed.Length && original[x] == changed[y])
                {
                    break;
                }
                if (y < changed.Length && (x == original.Length || lengths[x, y + 1] >= lengths[x + 1, y]))
                {
                    replacement.Add(changed[y++]);
                }
                else
                {
                    x++;
                }
            }
            result.Add(new(start, x, replacement.ToArray()));
        }
        return result;
    }
}
