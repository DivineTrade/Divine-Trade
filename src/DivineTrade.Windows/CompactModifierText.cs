// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Text;
using DivineTrade.Core;

namespace DivineTrade.Windows;

// Presentation only: preserve the exact displayed roll, including sign/precision.
// Move verified numeric ranges to the tooltip, never remove unknown annotations.
internal static class CompactModifierText
{
    public static string Format(ModifierLine line)
    {
        var text = line.Raw;
        if (line.Rolls.Count == 0) return text;
        var result = new StringBuilder(text.Length);
        int offset = 0;
        foreach (var roll in line.Rolls)
        {
            int start = text.IndexOf(roll.Raw, offset, StringComparison.Ordinal);
            while (start > 0 && (char.IsLetterOrDigit(text[start - 1]) || text[start - 1] == '.'))
                start = text.IndexOf(roll.Raw, start + 1, StringComparison.Ordinal);
            int paren = roll.Raw.IndexOf('(');
            if (start < 0 || paren < 0 || !roll.IsWithinRange) return text;
            result.Append(text, offset, start - offset);
            result.Append(roll.Raw[..paren].TrimEnd());
            offset = start + roll.Raw.Length;
        }
        result.Append(text, offset, text.Length - offset);
        return result.ToString();
    }
}
