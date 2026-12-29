// SPDX-License-Identifier: GPL-3.0-only
using System.Text.RegularExpressions;
namespace DivineTrade.Core;

// Normalize the game markup, not the item's meaning. RawText still contains
// the original clipboard, including markup and invisible characters.
internal static class ClipboardText
{
    private static readonly Regex Link = new(@"\[(?<ref>[\p{L}][^\[\]\r\n|]*)(?:\|(?<label>[^\[\]\r\n|]+))?\]", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    internal static string Clean(string text) => Link.Replace(text.Replace("\u200B", "").Replace("\uFEFF", "")
        .Replace('\u2212', '-'), m => m.Groups["ref"].Value.StartsWith("if:", StringComparison.OrdinalIgnoreCase) ? m.Value :
        m.Groups["label"].Success ? m.Groups["label"].Value : m.Groups["ref"].Value);
}
