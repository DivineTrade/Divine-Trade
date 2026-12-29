// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

internal static class ClipboardTokenizer
{
    internal static IReadOnlyList<ItemSection> Tokenize(string text)
    {
        var sections = new List<ItemSection>();
        var lines = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('\uFEFF').Split('\n'))
        {
            var line = ClipboardText.Clean(raw).Trim();
            if (line.Length >= 4 && line.All(c => c == '-'))
            {
                if (lines.Count > 0) sections.Add(new(sections.Count, lines.ToArray()));
                lines.Clear();
            }
            else if (line.Length > 0) lines.Add(line);
        }
        if (lines.Count > 0) sections.Add(new(sections.Count, lines.ToArray()));
        return sections;
    }
    internal static ItemProperty? SplitProperty(string line)
    {
        int colon = line.IndexOf(':');
        return colon > 0 ? new(line[..colon].Trim(), line[(colon + 1)..].Trim()) : null;
    }
}
