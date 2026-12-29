// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;
namespace DivineTrade.Core;

internal sealed class ModifierParser(ClipboardSchema schema)
{
    private static readonly Regex NumberRange = new(@"(?<actual>[+-]?\d+(?:\.\d+)?)\s*\(\s*(?<min>[+-]?\d+(?:\.\d+)?)(?:\s*[-–—−]\s*(?<max>[+-]?\d+(?:\.\d+)?))?\s*\)", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static readonly Regex TrailingTag = new(@"\(([^()]*)\)\s*$", RegexOptions.CultureInvariant);
    private readonly Regex _header = new(
        @"^\{\s*(?<kind>[^{}""()]+?)\s+" + Regex.Escape(schema.AdvancedModifierKeyword) +
        @"(?:\s+""(?<name>[^""]*)"")?(?:\s*\(\s*(?:(?<tierLabel>" + Regex.Escape(schema.AdvancedTierLabel) +
        @")|(?<rankLabel>" + Regex.Escape(schema.AdvancedRankLabel) + @"))\s*:\s*(?<tier>\d+)\s*\))?(?:\s+(?:—|–|--|-)\s+(?<tags>[^{}]*))?\s*\}$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    internal static bool IsHeader(string line) => line.StartsWith('{') && line.EndsWith('}');
    internal IReadOnlyList<ModifierGroup> Parse(IEnumerable<ItemSection> sections,bool normalAmulet=false)
    {
        var result = new List<ModifierGroup>();
        foreach (var section in sections)
        {
            string? header = null;
            var lines = new List<ModifierLine>();
            void Flush()
            {
                if (header is not null) result.Add(ParseHeader(section.Number, header, lines.ToArray()));
                lines.Clear(); header = null;
            }
            foreach (var raw in section.Lines)
            {
                if (schema.BuiltInSkillLines.Contains(raw, StringComparer.OrdinalIgnoreCase)) continue;
                if (IsHeader(raw)) { Flush(); header = raw; }
                else if (header is not null) lines.Add(ParseLine(raw));
                else
                {
                    var source = AnnotationSource(raw);
                    var kind = Lookup(schema.ModifierAnnotations, source);
                    // A plain copy may lack the Enhancement headers. Other items can
                    // also roll explicit Allocates stats, so keep their original source.
                    if(normalAmulet && source==null && BaseItemSearch.IsAllocationText(raw))
                        kind=ModifierKind.Enchant;
                    result.Add(new(section.Number, kind, kind == ModifierKind.Unknown ? null : source,
                        null, null, [], null, [ParseLine(raw)]));
                }
            }
            Flush();
        }
        return result.ToArray();
    }
    private ModifierGroup ParseHeader(int section, string raw, IReadOnlyList<ModifierLine> lines)
    {
        // Anointments use a standalone header without the usual Modifier keyword.
        if (raw[1..^1].Trim().Equals("Enhancement", StringComparison.OrdinalIgnoreCase)
            && lines.Count>0 && lines.All(line=>line.Raw.StartsWith("Allocates ",StringComparison.OrdinalIgnoreCase)))
            return new(section,ModifierKind.Enchant,null,null,null,[],raw,lines);
        var m = _header.Match(raw);
        if (!m.Success) return new(section, ModifierKind.Unknown, null, null, null, [], raw, lines);
        var type = m.Groups["kind"].Value.Trim();
        var kind = Lookup(schema.ModifierHeaderKinds, type);
        string? source = null;
        if (kind == ModifierKind.Unknown)
        {
            // Preserve a qualifier (e.g. Desecrated) separately from its affix slot.
            foreach (var label in schema.ModifierHeaderKinds.Keys.OrderByDescending(x => x.Length))
                if (type.EndsWith(" " + label, StringComparison.OrdinalIgnoreCase))
                { kind = Lookup(schema.ModifierHeaderKinds, label); source = type[..^(label.Length + 1)].Trim(); break; }
        }
        if (kind is ModifierKind.Unknown or ModifierKind.Special) source ??= type;
        int? tier = int.TryParse(m.Groups["tier"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int t) && t > 0 ? t : null;
        string? name = m.Groups["name"].Success ? m.Groups["name"].Value : null;
        var tags = m.Groups["tags"].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        // A fractured desecrated/crafted affix belongs to the fractured
        // source. Other known annotations are used if the header has no
        // special source. Preserve unknown qualifiers instead of guessing.
        if (kind != ModifierKind.Unknown) lines = WithoutReminders(lines);
        var annotations = lines.Select(line => AnnotationSource(line.Raw)).Where(x => x is not null).ToArray();
        if (source is not null && source.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Contains("Fractured", StringComparer.OrdinalIgnoreCase))
            source = "Fractured";
        if (kind is ModifierKind.Prefix or ModifierKind.Suffix)
        {
            if (annotations.Any(x => string.Equals(x, "fractured", StringComparison.OrdinalIgnoreCase)))
                source = "Fractured";
            else if (source is null)
                {
                    source = annotations.FirstOrDefault(x => Lookup(schema.ModifierAnnotations, x) is ModifierKind.Crafted or ModifierKind.Special);
                    if (source is not null && source.Equals("crafted", StringComparison.OrdinalIgnoreCase)) source = "Crafted";
                }
        }
        bool crafted = kind == ModifierKind.Crafted || Lookup(schema.ModifierHeaderKinds, source) == ModifierKind.Crafted;
        if (m.Groups["rankLabel"].Success)
        {
            if (!crafted) return new(section, ModifierKind.Unknown, type, name, null, tags, raw, lines);
            return new ModifierGroup(section, kind, source, name, null, tags, raw, lines) { CraftedRank = tier };
        }
        return new(section, kind, source, name, tier, tags, raw, lines);
    }
    private string? AnnotationSource(string line)
    {
        var sources = new List<string>();
        var text = line.TrimEnd();
        while (true)
        {
            var match = TrailingTag.Match(text);
            if (!match.Success) break;
            var label = match.Groups[1].Value.Trim();
            if (Lookup(schema.ModifierAnnotations, label) == ModifierKind.Unknown) break;
            sources.Add(label);
            text = text[..match.Index].TrimEnd();
        }
        return sources.FirstOrDefault(x => x.Equals("fractured", StringComparison.OrdinalIgnoreCase)) ??
               sources.FirstOrDefault();
    }

    // Only peel off a complete, standalone parenthetical explanation.
    // Inline "(...)" content and unfinished parentheses remain visible.
    private static IReadOnlyList<ModifierLine> WithoutReminders(IReadOnlyList<ModifierLine> lines)
    {
        var kept = new List<ModifierLine>();
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Raw.StartsWith('('))
            {
                int depth = 0;
                bool skipped = false;
                for (int end = i; end < lines.Count && !skipped; end++)
                {
                    var candidate = lines[end].Raw;
                    for (int j = 0; j < candidate.Length; j++)
                    {
                        if (candidate[j] == '(') depth++;
                        else if (candidate[j] == ')') depth--;
                        if (depth != 0) continue;
                        if (j == candidate.Length - 1) { i = end; skipped = true; }
                        else end = lines.Count; // trailing text is part of an effect
                        break;
                    }
                }
                if (skipped) continue;
            }
            kept.Add(lines[i]);
        }
        return kept.ToArray();
    }
    private static ModifierKind Lookup(Dictionary<string, string> map, string? label)
    {
        if (label is null) return ModifierKind.Unknown;
        var value = map.FirstOrDefault(p => p.Key.Equals(label, StringComparison.OrdinalIgnoreCase)).Value;
        return Enum.TryParse<ModifierKind>(value, true, out var kind) && Enum.IsDefined(kind) ? kind : ModifierKind.Unknown;
    }
    private ModifierLine ParseLine(string raw)
    {
        var rolls = new List<ModifierRoll>();
        foreach (Match m in NumberRange.Matches(raw))
        {
            if (m.Index > 0 && (char.IsLetterOrDigit(raw[m.Index - 1]) || raw[m.Index - 1] == '.')) continue;
            if (!Read(m, "actual", out var actual) || !Read(m, "min", out var min)) continue;
            decimal max = min;
            if (m.Groups["max"].Success && !Read(m, "max", out max)) continue;
            // Roll grammar is configured by locale, independently of trade-stat mappings.
            // A descending range is only reordered for a recognized semantic pattern;
            // malformed unrecognized ranges are deliberately discarded.
            if (min > max && DescendingRollRules.Matches(schema, raw, m.Index, m.Length, min, max))
                (min, max) = (max, min);
            if (min <= max) rolls.Add(new(actual, min, max, m.Value));
        }
        return new(raw, rolls.ToArray());
    }
    private static bool Read(Match m, string key, out decimal n) => decimal.TryParse(m.Groups[key].Value,
        NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n);
}

// Reusable numeric-roll grammar. Adding another exceptional family requires JSON only.
internal static class DescendingRollRules
{
    internal static bool Matches(ClipboardSchema schema, string raw, int index, int length, decimal min, decimal max)
    {
        var after = raw[(index + length)..].TrimStart();
        if (after.StartsWith('%')) after = after[1..].TrimStart();
        if (schema.DescendingRollQualifiers.Any(word =>
            after.StartsWith(word, StringComparison.OrdinalIgnoreCase) &&
            (after.Length == word.Length || !char.IsLetter(after[word.Length]))))
            return true;
        var before = raw[..index].Trim();
        return schema.DescendingRollPatterns.Any(rule =>
            (!rule.RequireNegativeEndpoints || (min < 0 && max < 0)) &&
            before.Equals(rule.Prefix, StringComparison.OrdinalIgnoreCase) &&
            raw[(index + length)..].Trim().Equals(rule.Suffix, StringComparison.OrdinalIgnoreCase));
    }
}
