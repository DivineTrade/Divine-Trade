// SPDX-License-Identifier: GPL-3.0-only
using System.Security.Cryptography;
using System.Text;

namespace DivineTrade.Core;

// Session-local only. Clipboard text cannot reliably distinguish two
// physically different items with exactly the same displayed properties.
public sealed class HighlightFeedbackGate(int capacity = 8192)
{
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private readonly int _capacity = Math.Clamp(capacity, 1, 8192);
    public static bool IsCategory(string? category) => category is not null && HighlightCategories.All.ContainsKey(category);

    public static IOrderedEnumerable<HighlightMatch> Ordered(HighlightEvaluation highlights) =>
        highlights.Matches.OrderByDescending(m=>HighlightCategories.Find(m.Category)?.Priority??0);

    public static HighlightMatch? Animation(HighlightEvaluation highlights,bool enabled) =>
        enabled ? Ordered(highlights).FirstOrDefault(m=>IsCategory(m.Category)) : null;

    public static bool HasAudibleMatch(HighlightEvaluation highlights) =>
        highlights.Matches.Any(m=>IsCategory(m.Category) && m.PlaySound);

    // Call only after a successful, visible inspection. No match/disabled
    // feedback must not consume the item's first-notification opportunity.
    public bool TryTrigger(string? clipboard, string? category, bool enabled, bool oncePerItem)
    {
        if (!enabled || !IsCategory(category) || string.IsNullOrWhiteSpace(clipboard)) return false;
        string normalized = clipboard.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r','\n');
        normalized = string.Join("\n", normalized.Split('\n').Select(line=>line.TrimEnd())).Trim();
        if (normalized.Length == 0) return false;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
        bool known = _seen.Contains(key);
        if (!known && _seen.Count < _capacity) _seen.Add(key);
        else if (!known && oncePerItem) return false; // fail quiet after the bound, never re-alert old items
        return !oncePerItem || !known;
    }
}
