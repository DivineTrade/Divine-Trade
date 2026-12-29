// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

internal sealed record ItemHeader(string ItemClass, string Rarity, string Name, string BaseType);
internal sealed class ItemHeaderParser(ClipboardSchema schema)
{
    internal bool TryParse(IReadOnlyList<string> lines, out ItemHeader? header, bool allowMissingClass = false)
    {
        header = null;
        int classIndex = -1, rarityIndex = -1;
        string? itemClass = null, rarity = null;
        for (int i = 0; i < lines.Count; i++)
        {
            var p = ClipboardTokenizer.SplitProperty(lines[i]);
            if (p is null) continue;
            if (p.Label.Equals(schema.ItemClass, StringComparison.OrdinalIgnoreCase))
            { if (classIndex >= 0) return false; classIndex = i; itemClass = p.Value; }
            else if (p.Label.Equals(schema.Rarity, StringComparison.OrdinalIgnoreCase))
            { if (rarityIndex >= 0) return false; rarityIndex = i; rarity = p.Value; }
        }
        if (rarityIndex < 0 || rarityIndex <= classIndex || rarityIndex + 1 >= lines.Count ||
            string.IsNullOrWhiteSpace(rarity)) return false;
        if (classIndex < 0)
        {
            if (!allowMissingClass || rarityIndex != 0) return false;
            itemClass = "";
        }
        else if (string.IsNullOrWhiteSpace(itemClass)) return false;
        header = new(itemClass!, rarity, lines[rarityIndex + 1], lines[^1]);
        return true;
    }
}
