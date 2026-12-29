// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DivineTrade.Core;

namespace DivineTrade.Windows;

// Original modifiers precede derived stats. The order is presentation-only.
internal enum CompactStatSection { Rune, Implicit, Prefix, Suffix, Other, Pseudo }

// Presentation only: never hide an active modifier or infer a tier or native stat ID. Collapsed item filters have an explicit summary.
internal static class CompactFilterPresentation
{
    public static bool CanHide(TradeFilterRow row, bool selected, IReadOnlySet<string> covered, ModifierGroup? group = null) =>
        InspectionPageLayout.CoveredByPseudo(row,selected,covered,group);

    // Advanced is a view policy only. The same underlying rows and choices
    // survive switching; covered originals are never omitted from the draft.
    public static bool ShowRow(bool advanced, bool coveredAndRedundant) =>
        advanced || !coveredAndRedundant;

    public static (bool Summary, bool Children, bool Flat) HybridLayout(bool advanced,
        bool expanded, bool mods, bool ids, bool missingId) =>
        advanced ? (false, true, true) : (true, expanded || mods || ids || missingId, false);

    public static CompactStatSection Section(TradeFilterRow row, ModifierGroup? group) =>
        row.Field == TradeField.PseudoStat ? CompactStatSection.Pseudo : group?.Kind switch
        {
            ModifierKind.Rune => CompactStatSection.Rune,
            ModifierKind.Implicit => CompactStatSection.Implicit,
            ModifierKind.Prefix => CompactStatSection.Prefix,
            ModifierKind.Suffix => CompactStatSection.Suffix,
            _ => CompactStatSection.Other
        };

    // Use numeric clipboard positions, not label, tier, smart priority or lexical key order.
    // Unknown/new sources remain visible in Other; do not infer an affix slot.
    public static IReadOnlyList<TradeFilterRow> OrderStats(IEnumerable<TradeFilterRow> rows,
        IReadOnlyList<ModifierGroup> modifiers)
    {
        var positions = new Dictionary<string, (int Group, int Line)>(System.StringComparer.Ordinal);
        for (int g = 0; g < modifiers.Count; g++)
            for (int l = 0; l < modifiers[g].Lines.Count; l++)
                positions[$"mod:{g}:{l}"] = (g, l);
        return rows.Where(row => row.IsStat).OrderBy(row =>
        {
            bool found = row.Field == TradeField.ExactStat && positions.TryGetValue(row.Key, out _);
            var position = found ? positions[row.Key] : (Group: int.MaxValue, Line: int.MaxValue);
            return (Section(row, found ? modifiers[position.Group] : null), position.Group, position.Line);
        }).ToArray();
    }

    // A separator belongs to the first visible row of each subsequent non-empty section.
    // Hidden rows cannot create a separator or change the current section.
    public static IReadOnlyList<bool> SectionBreaks(IEnumerable<CompactStatSection?> visibleSections)
    {
        var result = new List<bool>();
        CompactStatSection? previous = null;
        foreach (var section in visibleSections)
        {
            result.Add(section.HasValue && previous.HasValue && section != previous);
            if (section.HasValue) previous = section;
        }
        return result;
    }

    // A hybrid is one clipboard ModifierGroup, even when it exposes multiple
    // independent search stats. A hidden leading line must not lose the shared tag.
    public static IReadOnlyList<bool> AffixContinuations(IEnumerable<(ModifierGroup? Group, bool Visible)> lines)
    {
        var result = new List<bool>();
        ModifierGroup? previous = null;
        foreach (var (group, visible) in lines)
        {
            result.Add(visible && group is not null && object.ReferenceEquals(previous, group));
            if (visible) previous = group;
        }
        return result;
    }

    // Group only consecutive rows from the same confirmed advanced modifier header.
    // Equal tiers/names never establish identity; ordinary unheaded lines are not grouped.
    public static IReadOnlyList<(int Start, int Count)> AffixRuns(
        IReadOnlyList<(TradeFilterRow Row, ModifierGroup? Group)> rows)
    {
        var result = new List<(int Start, int Count)>();
        for (int i = 0; i < rows.Count;)
        {
            int end = i + 1;
            var (row, group) = rows[i];
            if (row.Field == TradeField.ExactStat && group is { IsAdvanced: true, Lines.Count: > 1 } &&
                group.Kind != ModifierKind.Unknown)
                while (end < rows.Count && rows[end].Row.Field == TradeField.ExactStat &&
                    object.ReferenceEquals(group, rows[end].Group)) end++;
            result.Add((i, end - i));
            i = end;
        }
        return result;
    }

    // A band is one visible affix, not one TradeStat. The first visible
    // row owns the tier label even if another contribution was hidden.
    public static IReadOnlyList<(bool Grouped, bool Continuation)> VisibleAffixBands(
        IReadOnlyList<(TradeFilterRow Row, ModifierGroup? Group, bool Visible)> rows)
    {
        var result = new (bool Grouped, bool Continuation)[rows.Count];
        var visible = rows.Select((row, index) => (row, index)).Where(e => e.row.Visible).ToArray();
        foreach (var (start, count) in AffixRuns(visible.Select(e => (e.row.Row, e.row.Group)).ToArray()))
            if (count > 1)
                for (int i = start; i < start + count; i++)
                    result[visible[i].index] = (true, i > start);
        return result;
    }

    public static string AffixLabel(IEnumerable<TradeFilterRow> rows, ModifierGroup group) =>
        string.Join(" | ", rows.Select(row => Label(row, null, group)));

    public static bool? AffixSelection(IEnumerable<bool> selected)
    {
        var values = selected.ToArray();
        return !values.Any(v => v) ? false : values.All(v => v) ? true : null;
    }

    public static string OptionLabel(TradeFilterRow row, string option) => row.Field == TradeField.Category
        ? TradeCategories.ForId(option)?.Label ?? option : option;

    public static (string Label, string Hint) ItemFilterSummary(IReadOnlyList<TradeFilterChoice> choices, PriceCheckSettings settings)
    {
        var active = choices.Where(c => c.Selected && !c.Row.IsStat).ToArray();
        var label = $"{active.Length} item filters · {settings.Mode}";
        if (settings.Corruption != "any") label += settings.Corruption == "true" ? " · Corrupted" : " · Not corrupted";
        if (settings.Listing != "securable") label += " · " + PriceCheckSettings.ListingLabel(settings.Listing);
        var details = active.Select(c => c.Row.Label + ": " + (c.Row.IsOption ? OptionLabel(c.Row, c.Option) :
            $"{(c.Minimum.Length == 0 ? "—" : c.Minimum)} – {(c.Maximum.Length == 0 ? "—" : c.Maximum)}"));
        return (label, string.Join("\n", new[] { $"League: {settings.League}", $"Listing: {PriceCheckSettings.ListingLabel(settings.Listing)}", $"Corruption filter: {settings.Corruption}" }.Concat(details)));
    }

    public static string ModifierDetail(TradeFilterRow row, ModifierGroup? group, PseudoStatRow? pseudo)
    {
        if (pseudo is not null) return string.Join("\n", pseudo.Contributions.Select(c => c.Line.Raw).Distinct(System.StringComparer.Ordinal));
        if (group is null) return "";
        var parts = row.Key.Split(':');
        var raw = parts.Length == 3 && int.TryParse(parts[2], out var line) && line >= 0 && line < group.Lines.Count ? group.Lines[line].Raw : "";
        return string.Join(" · ", new[] { group.Name, group.Source, raw == row.Label ? null : raw }.Where(t => !string.IsNullOrWhiteSpace(t)));
    }

    // Display-only damage contributions. Use the actual DPS calculated from
    // the clipboard's weapon properties; never reapply individual affixes.
    public static IReadOnlyList<(string Type, string Text)> DpsParts(DpsResult dps)
    {
        if (dps.Total is not > 0 || dps.Warnings.Count != 0) return [];
        return dps.Breakdown.Where(part => part.Dps > 0).Select(part =>
        {
            string value = part.Dps.ToString("0.##", CultureInfo.InvariantCulture);
            if (value == "0") value = "<0.01";
            string type = part.Type switch
            {
                "Physical" => "Phys",
                "Elemental (combined)" => "Elemental",
                _ => part.Type
            };
            return (part.Type, value + " " + type);
        }).ToArray();
    }

    public static string Label(TradeFilterRow row, PseudoStatRow? pseudo, ModifierGroup? group = null)
    {
        if (row.Field == TradeField.Category) return row.Label + " · " + OptionLabel(row, row.Option ?? "");
        // The R tag already identifies a rune; keep its raw annotation in the row hint.
        if (row.Field == TradeField.ExactStat && group?.Kind == ModifierKind.Rune &&
            row.Label.EndsWith(" (rune)", System.StringComparison.OrdinalIgnoreCase)) return row.Label[..^7];
        if (row.Field == TradeField.ExactStat || row.IsOption || row.Actual is not decimal actual) return row.Label;
        string number = actual.ToString("0.##", CultureInfo.InvariantCulture);
        if (pseudo?.Unit == "percent") number += "%";
        return row.Label + " · " + number;
    }

    public static bool UsesRuneIcon(TradeFilterRow row, ModifierGroup? group) =>
        row.Field == TradeField.ExactStat && group?.Kind == ModifierKind.Rune;

    // A display-only abbreviation: tiers and crafting ranks are never inferred from rolls.
    public static string InlineTag(TradeFilterRow row, ModifierGroup? group)
    {
        if (row.Field == TradeField.PseudoStat)
        {
            int sources = row.SourceKeys.Distinct(System.StringComparer.Ordinal).Count();
            return sources > 1 ? $"Pseudo ×{sources}" : "Pseudo";
        }
        if (!row.IsStat) return "";
        if (group is null) return "?";
        if (ModifierVisual.SourceLabel(group) is { } source) return source;
        string kind = group.Kind switch
        {
            ModifierKind.Prefix => "P", ModifierKind.Suffix => "S",
            ModifierKind.Implicit => "I", ModifierKind.Explicit => "E",
            ModifierKind.Unique => "U", ModifierKind.Rune => "R",
            ModifierKind.Enchant => "En", ModifierKind.Crafted => "C",
            ModifierKind.Special => "Sp", _ => "?"
        };
        if (group.Tier is > 0) kind += group.Tier.Value.ToString(CultureInfo.InvariantCulture);
        else if (group.Kind is ModifierKind.Prefix or ModifierKind.Suffix) kind += "?";
        return kind;
    }
}
