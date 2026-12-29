// SPDX-License-Identifier: GPL-3.0-only
namespace DivineTrade.Core;

public enum ModifierKind { Unknown, Prefix, Suffix, Implicit, Explicit, Unique, Rune, Enchant, Crafted, Special }
// Only the item's own clipboard can supply these values. No tier/range inference.
public sealed record ModifierRoll(decimal Actual, decimal Min, decimal Max, string Raw)
{
    public bool IsWithinRange => Min <= Actual && Actual <= Max;
}
public sealed record ModifierLine(string Raw, IReadOnlyList<ModifierRoll> Rolls);
public sealed record ModifierGroup(int Section, ModifierKind Kind, string? Source, string? Name, int? Tier,
    IReadOnlyList<string> Tags, string? RawHeader, IReadOnlyList<ModifierLine> Lines)
{
    public int? CraftedRank { get; init; }
    public bool IsAdvanced => RawHeader is not null;
}
