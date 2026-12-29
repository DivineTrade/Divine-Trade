// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.Text.RegularExpressions;
namespace DivineTrade.Core;

public sealed record DamageRange(decimal Min, decimal Max) { public decimal Average => (Min + Max) / 2m; }
public sealed record DamageRow(string Type, DamageRange Range, decimal Dps);
public sealed record DpsResult(decimal? Total, decimal? Physical, decimal? Elemental, decimal? Chaos, decimal? AttacksPerSecond,
    IReadOnlyList<DamageRow> Breakdown, IReadOnlyList<string> Warnings);

// Informational estimate, deliberately not part of the actual DPS or trade model.
public sealed record QualityDpsEstimate(decimal CurrentQuality, decimal Total, decimal Physical);

public sealed class WeaponDps(ClipboardSchema schema)
{
    private static readonly Regex RangePattern = new(@"^\s*(\d+(?:\.\d+)?)\s*[-–—−]\s*(\d+(?:\.\d+)?)\s*$", RegexOptions.CultureInvariant);
    private static readonly Regex TrailingAnnotation = new(@"\s*\(([^()]*)\)\s*$", RegexOptions.CultureInvariant);
    private readonly HashSet<string> _annotations = new(schema.NumericAnnotations, StringComparer.OrdinalIgnoreCase);
    private static bool Number(string s, out decimal n) => decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out n) && n >= 0 && n <= 1_000_000_000m;
    public DpsResult Calculate(ParsedItem item)
    {
        var warnings = new List<string>();
        var values = new Dictionary<string, DamageRange>();
        bool invalid = false;
        var known = schema.Roles.Values.SelectMany(x => x).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var property in item.Properties)
        {
            if (!known.Contains(property.Label) && property.Label.EndsWith(" Damage", StringComparison.OrdinalIgnoreCase))
            { warnings.Add($"Unrecognised damage property: {property.Label}."); invalid = true; }
        }
        var rate = Find("attackRate");
        decimal? aps = null;
        if (rate is not null)
        {
            if (Number(Clean(rate), out decimal n) && n > 0) aps = n;
            else { warnings.Add("Invalid attacks-per-second property."); invalid = true; }
        }
        string? elementalText = null;
        foreach (var role in new[] { "physical", "elemental", "fire", "cold", "lightning", "chaos" })
        {
            var raw = Find(role);
            if (raw is null) continue;
            if (role == "elemental") elementalText = raw;
            if (TryRanges(raw, out var range)) values[role] = range;
            else { warnings.Add($"Cannot read {role} damage range: {raw}"); invalid = true; }
        }
        if (values.Count > 0 && aps is null) warnings.Add("No usable attack rate; weapon DPS is unavailable.");
        if (values.Count == 0 || aps is null || invalid) return new(null, null, null, null, aps, [], warnings);
        var typed = new[] { "fire", "cold", "lightning" }.Where(values.ContainsKey).ToArray();
        var typedTotal = new DamageRange(typed.Sum(k => values[k].Min), typed.Sum(k => values[k].Max));
        bool hasAggregate = values.TryGetValue("elemental", out var aggregate);
        if (hasAggregate && typed.Length > 0 && aggregate != typedTotal)
            warnings.Add("Combined and individual elemental ranges differ. Combined elemental damage takes precedence; individual breakdown omitted.");
        var rows = new List<DamageRow>();
        Add("physical", "Physical");
        if (hasAggregate)
        {
            if (typed.Length > 0 && aggregate == typedTotal) foreach (var k in typed) Add(k, Capital(k));
            else if (typed.Length == 0 && elementalText is not null &&
                     TryElementalParts(elementalText, out var individual))
            {
                // Some clipboard versions put per-element ranges inside the
                // single Elemental Damage property. They are a breakdown of
                // the aggregate, never additional damage.
                foreach (var key in new[] { "fire", "cold", "lightning" })
                    if (individual.TryGetValue(key, out var part))
                        rows.Add(new(Capital(key), part, part.Average * aps.Value));
            }
            else Add("elemental", "Elemental (combined)");
        }
        else foreach (var k in typed) Add(k, Capital(k));
        Add("chaos", "Chaos");
        decimal physical = values.TryGetValue("physical", out var p) ? p.Average * aps.Value : 0;
        decimal elemental = (hasAggregate ? aggregate! : typedTotal).Average * aps.Value;
        decimal chaos = values.TryGetValue("chaos", out var c) ? c.Average * aps.Value : 0;
        return new(physical + elemental + chaos, physical, elemental, chaos, aps, rows, warnings);

        string? Find(string key)
        {
            var matches = item.Properties.Where(p => schema.Roles[key].Contains(p.Label, StringComparer.OrdinalIgnoreCase)).ToArray();
            if (matches.Length > 1) { warnings.Add($"Duplicate {key} properties; DPS unavailable."); invalid = true; }
            return matches.FirstOrDefault()?.Value;
        }
        void Add(string key, string display) { if (values.TryGetValue(key, out var r)) rows.Add(new(display, r, r.Average * aps.Value)); }
    }
    // PoE 2 martial weapon quality is a multiplicative physical-damage modifier.
    // Use displayed physical DPS, which already includes quality, local mods and runes.
    // Rounded clipboard damage means this is an estimate, not an exact crafting simulation.
    public QualityDpsEstimate? EstimateAtTwentyQuality(ParsedItem item, DpsResult actual)
    {
        if (actual.Total is not decimal total || actual.Physical is not decimal physical || physical <= 0m ||
            !schema.Roles.TryGetValue("quality", out var labels) ||
            item.States.Contains("Unidentified", StringComparer.OrdinalIgnoreCase)) return null;
        // Fail closed on visible quality-related modifiers: alternate quality effects are not modelled.
        if (item.OtherSections.SelectMany(s => s.Lines).Any(l => l.Contains("quality", StringComparison.OrdinalIgnoreCase))) return null;
        var matches = item.Properties.Where(p => labels.Contains(p.Label, StringComparer.OrdinalIgnoreCase)).ToArray();
        if (matches.Length > 1) return null;
        decimal quality = 0m; // A standard weapon without a quality property has zero displayed quality.
        if (matches.Length == 1)
        {
            var value = Clean(matches[0].Value);
            if (value.StartsWith('+')) value = value[1..];
            if (!value.EndsWith('%') || !Number(value[..^1], out quality)) return null;
        }
        if (quality >= 20m) return null; // No upgrade projection at or above the requested target.
        decimal projectedPhysical = physical * 120m / (100m + quality);
        return new(quality, total - physical + projectedPhysical, projectedPhysical);
    }
    private static string Capital(string s) => char.ToUpperInvariant(s[0]) + s[1..];
    // Remove only recognised suffixes from individual numeric values. Never alter raw item text.
    private string Clean(string s)
    {
        s = s.Trim();
        while (true)
        {
            var match = TrailingAnnotation.Match(s);
            if (!match.Success || !_annotations.Contains(match.Groups[1].Value.Trim())) return s;
            s = s[..match.Index].TrimEnd();
        }
    }
    private bool TryElementalParts(string raw, out Dictionary<string, DamageRange> ranges)
    {
        ranges = new(StringComparer.OrdinalIgnoreCase);
        foreach (var part in raw.Split(','))
        {
            string text = part.Trim();
            string? type = null;
            while (TrailingAnnotation.Match(text) is { Success: true } tag)
            {
                string annotation = tag.Groups[1].Value.Trim().ToLowerInvariant();
                if (annotation is "fire" or "cold" or "lightning")
                {
                    if (type is not null && type != annotation) return false;
                    type = annotation;
                }
                else if (annotation is not ("elemental" or "augmented" or "unaugmented"))
                    return false;
                text = text[..tag.Index].TrimEnd();
            }
            // A mixed/unlabelled aggregate cannot be safely assigned to
            // elements. Keep its known aggregate DPS rather than guessing.
            if (type is null || !TryRanges(part, out var range)) return false;
            ranges[type] = ranges.TryGetValue(type, out var previous)
                ? new(previous.Min + range.Min, previous.Max + range.Max) : range;
        }
        return ranges.Count > 0;
    }
    private bool TryRanges(string raw, out DamageRange range)
    {
        decimal low = 0, high = 0; range = new(0, 0);
        var parts = raw.Split(',');
        if (parts.Length > 16) return false;
        foreach (var part in parts)
        {
            var m = RangePattern.Match(Clean(part));
            if (!m.Success || !Number(m.Groups[1].Value, out var min) || !Number(m.Groups[2].Value, out var max) || min > max) return false;
            low += min; high += max;
        }
        range = new(low, high); return true;
    }
}
