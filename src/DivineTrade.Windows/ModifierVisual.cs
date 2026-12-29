// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using DivineTrade.Core;

namespace DivineTrade.Windows;

// Pure presentation policy; no guessed tiers, slots or game-specific numeric rolls.
internal static class ModifierVisual
{
    internal static bool Crafted(ModifierGroup group) => group.Kind == ModifierKind.Crafted ||
        (string.Equals(group.Source, "crafted", StringComparison.OrdinalIgnoreCase) ||
         string.Equals(group.Source, "master crafted", StringComparison.OrdinalIgnoreCase));

    internal static bool Desecrated(ModifierGroup group) =>
        string.Equals(group.Source, "desecrated", StringComparison.OrdinalIgnoreCase);

    internal static string TextColorKey(ModifierGroup group)
    {
        if (Crafted(group)) return "CraftedMod";
        if (Desecrated(group)) return "ExplicitMod"; // a translucent green row identifies the source
        if (group.Kind is ModifierKind.Rune or ModifierKind.Enchant or ModifierKind.Special ||
            group.Source is not null && new[] { "fractured", "sanctified", "socketed" }.Contains(group.Source, StringComparer.OrdinalIgnoreCase))
            return "SpecialMod";
        return group.Kind switch
        {
            ModifierKind.Implicit => "ImplicitMod",
            ModifierKind.Prefix or ModifierKind.Suffix or ModifierKind.Explicit or ModifierKind.Unique => "ExplicitMod",
            _ => "Text"
        };
    }

    internal static string? SourceAccentKey(ModifierGroup? group) =>
        group is null ? null : Crafted(group) ? "CraftedMod" : Desecrated(group) ? "DesecratedModAccent" : null;

    internal static string? BackgroundKey(ModifierGroup? group) =>
        group is not null && Desecrated(group) ? "DesecratedModTint" : null;

    // Source labels are presentation only. The underlying affix slot remains
    // available for grouping, source-specific trade resolution and tooltips.
    internal static string? SourceLabel(ModifierGroup group)
    {
        if (Crafted(group) || group.CraftedRank is > 0)
            return WithNumber("C", group.CraftedRank is > 0 ? group.CraftedRank : group.Tier);
        if (Desecrated(group)) return WithNumber("D", group.Tier);
        return null;

        static string WithNumber(string prefix, int? number) => number is > 0
            ? prefix + number.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : prefix;
    }

    internal static string Label(ModifierGroup group)
    {
        if (SourceLabel(group) is { } source) return source;
        var prefix = group.Kind switch
        {
            ModifierKind.Prefix => "P", ModifierKind.Suffix => "S", ModifierKind.Implicit => "I",
            ModifierKind.Rune => "R", ModifierKind.Enchant => "E", _ => "T"
        };
        if (group.Tier is int tier && tier > 0)
            return prefix + tier.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return prefix == "T" ? "—" : prefix;
    }

    internal static string ColorKey(ModifierGroup group) => group.Kind switch
    {
        ModifierKind.Prefix => "PrefixInk", ModifierKind.Suffix => "SuffixInk", _ => "Muted"
    };

    // Two endpoints of a displayed damage interval have the same unit. Sum their
    // actual/min/max values, rather than averaging percentiles of different spans.
    // Do not generalize this to unrelated stats or incomplete/unknown formats.
    private const string Endpoint = @"[+-]?\d+(?:\.\d+)?(?:\s*\([^()]*\))?";
    private static readonly Regex DamageInterval = new(
        @"^Adds\s+(?<first>" + Endpoint + @")\s+to\s+(?<second>" + Endpoint + @")\s+(?:[A-Za-z]+\s+)*Damage\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static RollBar? SingleBar(ModifierLine line)
    {
        var rolls = line.Rolls;
        if (rolls.Count == 0 || rolls.Any(r => !r.IsWithinRange)) return null;
        var interval = DamageInterval.Match(line.Raw);
        if (interval.Success)
        {
            // Both numeric annotations must belong to the two endpoints, not other values.
            if (rolls.Count != 2 || interval.Groups["first"].Value != rolls[0].Raw ||
                interval.Groups["second"].Value != rolls[1].Raw) return null;
        }
        else if (rolls.Count != 1) return null;
        try
        {
            decimal min = rolls.Sum(r => r.Min), max = rolls.Sum(r => r.Max), actual = rolls.Sum(r => r.Actual);
            if (max <= min) return null;
            string hint = interval.Success
                ? FormattableString.Invariant($"Combined endpoints: {actual} [{min}–{max}] · {line.Raw}")
                : rolls[0].Raw;
            return new((double)((actual - min) / (max - min)), hint, 48);
        }
        catch (OverflowException) { return null; }
    }

    // A row may contain contributions from distinct affixes ONLY if its caller has
    // established that they describe the same stat and may be displayed together.
    // The current inspector keeps affixes separate; no merging based on text alone.
    internal static IReadOnlyList<RollBar> Bars(params RollContribution[] contributions)
    {
        if (contributions.Length == 0 ||
            contributions.Select(c => c.Group).Distinct(ReferenceEqualityComparer.Instance).Count() != contributions.Length ||
            contributions.Any(c => !c.Group.Lines.Any(l => ReferenceEquals(l, c.Line)))) return [];
        var bars = contributions.Select(c => SingleBar(c.Line)).ToArray();
        if (bars.Any(b => b is null)) return []; // do not hide an unknown contributing roll
        double width = (48.0 - 2 * (bars.Length - 1)) / bars.Length;
        if (width < 4) return []; // too many contributions for a legible track
        return bars.OfType<RollBar>().Select(b => b with { TrackWidth = width }).ToArray();
    }

    // Hybrid affixes retain their single tier label and original stat lines. Each
    // line gets its own full-width bar, aligned with the corresponding text.
    internal static IReadOnlyList<DisplayLine> Lines(ModifierGroup group)
    {
        if (group.Lines.Count == 0) return [new(group.RawHeader ?? "", [], true)];
        return group.Lines.Select((line, i) => new DisplayLine(CompactModifierText.Format(line),
            Bars(new RollContribution(group, line)), i == 0)).ToArray();
    }

    internal sealed record RollContribution(ModifierGroup Group, ModifierLine Line);
    internal sealed record DisplayLine(string Text, IReadOnlyList<RollBar> Bars, bool First);

    // Summary rows only split a track when independently identified affixes contribute
    // to the same semantic stat. Cross-stat sums never get a roll-quality bar.
    internal static IReadOnlyList<SummaryBar> SummaryBars(PseudoStatRow row)
    {
        if (row.IsAggregate || row.Contributions.Count < 2 || row.Contributions.Any(c => c.StatId != row.Id)) return [];
        var cs = row.Contributions.ToArray();
        var bars = Bars(cs.Select(c => new RollContribution(c.Group, c.Line)).ToArray());
        return bars.Select((b, i) => new SummaryBar(b, ColorKey(cs[i].Group), Label(cs[i].Group))).ToArray();
    }
    internal sealed record SummaryBar(RollBar Bar, string ColorKey, string Label);

    internal static string? Special(ModifierGroup group)
    {
        if (Crafted(group)) return "Crafted";
        if (group.Kind == ModifierKind.Rune) return "Rune";
        if (group.Kind == ModifierKind.Enchant) return "Enchant";
        return group.Source?.ToLowerInvariant() switch
        {
            "desecrated" => "Desecrated", "fractured" => "Fractured", "sanctified" => "Sanctified",
            "socketed" => "Socketed", "bonded" => "Bonded", _ => null
        };
    }
    internal static string Glyph(string? special) => special switch
    {
        "Crafted" => "⚒", "Rune" => "◇", "Enchant" => "✧", "Desecrated" => "◆",
        "Fractured" => "◈", "Sanctified" => "✦", "Socketed" => "⊙", "Bonded" => "∞", _ => ""
    };

    // Keep unknown/implicit/special groups in source order. Within the affix area,
    // stable-partition the known prefixes/suffixes, without guessing unknown slots.
    internal static IReadOnlyList<OrderedModifier> Arrange(IReadOnlyList<ModifierGroup> groups)
    {
        var result = new List<OrderedModifier>();
        bool IsAffix(ModifierGroup g) => g.Kind is ModifierKind.Prefix or ModifierKind.Suffix;
        var first = groups.ToList().FindIndex(g => IsAffix(g));
        if (first < 0) return groups.Select(g => new OrderedModifier(g, false)).ToArray();
        foreach (var g in groups.Take(first)) result.Add(new(g, false));
        var prefixes = groups.Where(g => g.Kind == ModifierKind.Prefix).ToArray();
        var suffixes = groups.Where(g => g.Kind == ModifierKind.Suffix).ToArray();
        foreach (var g in prefixes) result.Add(new(g, false));
        for (int i = 0; i < suffixes.Length; i++) result.Add(new(suffixes[i], i == 0 && prefixes.Length > 0));
        foreach (var g in groups.Skip(first).Where(g => !IsAffix(g))) result.Add(new(g, false));
        return result;
    }
    internal sealed record RollBar(double Fraction, string Raw, double TrackWidth)
    {
        public double FilledWidth => TrackWidth * Fraction;
        public string Hint => Fraction.ToString("P0", System.Globalization.CultureInfo.InvariantCulture) + " of range · " + Raw;
    }
    internal sealed record OrderedModifier(ModifierGroup Group, bool SeparatorBefore);
}
