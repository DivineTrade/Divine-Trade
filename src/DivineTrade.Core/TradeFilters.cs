// SPDX-License-Identifier: GPL-3.0-only
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DivineTrade.Core;

public enum TradeMode { Pseudo, Exact, Category = 2 }
public enum TradeField { BaseType, UniqueName, Rarity, ItemLevel, TotalDps, PhysicalDps, ElementalDps, AttacksPerSecond, ExactStat, PseudoStat, Category }
public sealed record TradeFilterRow(string Key, TradeField Field, string Label, decimal? Actual, string? Option,
    string Hint, bool DefaultSelected = false)
{
    public ModifierTradeResolution? InspectionResolution { get; init; }
    public ResolvedTradeMapping? Mapping { get; init; }
    public IReadOnlyList<string> SourceKeys { get; init; } = [];
    public IReadOnlyList<ElementalDpsOption> ElementalOptions { get; init; } = [];
    public IReadOnlyList<string> AggregateTradeIds { get; init; } = [];
    internal AlternativeStat? Alternative { get; init; }
    public bool IsStat => Field is TradeField.ExactStat or TradeField.PseudoStat;
    public bool IsOption => Field is TradeField.BaseType or TradeField.UniqueName or TradeField.Rarity or TradeField.Category;
    public bool IsNumeric => !IsOption && Actual is not null;
}
public sealed record TradeFilterChoice(TradeFilterRow Row, bool Selected, string Minimum = "", string Maximum = "", string Option = "", string TradeId = "")
{
    public ElementalDpsScope ElementalScope { get; init; } = ElementalDpsScope.Any;
}
public sealed record TradeDraft(string League, string Status, string Corrupted, IReadOnlyList<TradeFilterChoice> Choices)
{
    public TabletCount? CountGroup { get; init; }
    public IReadOnlyList<SiteValue> Extra { get; init; } = [];
    public IReadOnlyDictionary<string,string> TemplateKeys { get; init; } = new Dictionary<string,string>();
}
public sealed record TradeLink(string Url, string Json, IReadOnlyList<string> Summary)
{
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

// No HTTP client, credentials, or remote search. The website receives only the explicitly selected criteria.
public static class TradeFilters
{
    public const string Site = "https://pathofexile2.com/trade/search/poe2/";
    private static readonly Regex Number = new(@"(?<![\d.])[+-]?[0-9]+(?:\.[0-9]+)?(?![\d.])", RegexOptions.CultureInvariant);
    private static readonly Regex StatId = new(@"\Aenchant\.stat_2954116742\|[0-9]{1,10}\z|\A(?:explicit|implicit|pseudo|fractured|crafted|enchant|rune|sanctum|desecrated|bonded)\.stat_[0-9]{1,20}\z|\Apseudo\.pseudo_[a-z0-9_]{1,100}\z", RegexOptions.CultureInvariant);
    private static readonly string[] Rarities = ["normal", "magic", "rare", "unique", "uniquefoil", "nonunique"];
    public static IReadOnlyList<TradeFilterRow> Rows(ParsedItem item, DpsResult dps, PseudoResult? pseudo, TradeMode mode, TradeMappings? mappings = null, TradeStatCatalog? catalog = null)
    {
        var rows = new List<TradeFilterRow>();
        // A gem or a currency item is an exact named commodity, not a
        // rolled equipment category. Its description does not produce stat filters.
        var kind = InspectionLayout.Kind(item);
        if (InspectionLayout.IdentityOnly(kind))
            return [new TradeFilterRow("base", TradeField.BaseType, kind == InspectionKind.Gem ? "Gem" : "Currency",
                null, item.BaseType, "Exact item type; no equipment mod filters.", true)];
        var sources = new List<(string Key, ModifierGroup Group, ModifierLine Line)>();
        for (int g = 0; g < item.Modifiers.Count; g++)
            for (int l = 0; l < item.Modifiers[g].Lines.Count; l++)
                sources.Add(($"mod:{g}:{l}", item.Modifiers[g], item.Modifiers[g].Lines[l]));
        var multi = new Dictionary<string, int>(StringComparer.Ordinal);
        var multiKeys = new HashSet<string>(StringComparer.Ordinal);
        if (catalog is not null)
        {
            for (int g = 0; g < item.Modifiers.Count; g++)
            {
                var group = item.Modifiers[g];
                if (!group.IsAdvanced || group.Kind == ModifierKind.Unknown) continue;
                for (int start = 0; start + 1 < group.Lines.Count; start++)
                {
                    // Only join exact official multi-line templates within
                    // one affix; ordinary hybrid affixes still have separate rows.
                    for (int len = Math.Min(8, group.Lines.Count - start); len >= 2; len--)
                    {
                        string label = string.Join("\n", group.Lines.Skip(start).Take(len)
                            .Select(l => TradeStatCatalog.WithoutSourceTag(DisplayText(l))));
                        var candidates = catalog.Candidates(label, group.Kind, group.Source, item);
                        if (!candidates.Any(stat => stat.Text.Contains('\n') && IsSupportedStatId(stat.Id, false))) continue;
                        multi[$"mod:{g}:{start}"] = len;
                        for (int k = start; k < start + len; k++) multiKeys.Add($"mod:{g}:{k}");
                        start += len - 1;
                        break;
                    }
                }
            }
        }
        string rarity = item.Rarity.ToLowerInvariant();
        // Comparison modes use the actual item category, not the exact base.
        // Exact and uniques retain identity. Unknown categories fall back
        // to the existing explicit base filter; magic names are never guessed.
        var category = TradeCategories.ForItemClass(item.ItemClass);
        if (EndgamePricing.IsEndgame(item) && rarity != "unique")
        {
            var exact = EndgamePricing.ExactBase(item);
            if ((EndgamePricing.IsWaystone(item) || exact is null) && category is not null)
                rows.Add(new("category", TradeField.Category, "Category", null, category.Id,
                    EndgamePricing.IsWaystone(item) ? "Waystones are compared by tier and optional modifiers." :
                        "Exact base is unavailable. Use advanced item copy for a base-specific comparison.", true));
            else
                rows.Add(new("base", TradeField.BaseType, "Base / type", null, exact,
                    "Exact endgame item type.", exact is not null));
        }
        else if (mode is (TradeMode.Pseudo or TradeMode.Category) && category is not null && rarity is ("normal" or "magic" or "rare"))
            rows.Add(new("category", TradeField.Category, "Category", null, category.Id,
                "Compare within " + category.Label + "; exact base available in Exact mode.", true));
        else
            rows.Add(new("base", TradeField.BaseType, "Base / type", null, rarity == "magic" ? item.CanonicalBaseType ?? item.BaseType : item.BaseType,
                "Editable. Confirm the exact base name on the trade site; magic names can include affixes.", rarity is "normal" or "rare" or "unique"));
        if (rarity == "unique") rows.Add(new("name", TradeField.UniqueName, "Unique name", null, item.Name, "Unique identity, not a random rare name.", true));
        if (Rarities.Contains(rarity, StringComparer.Ordinal)) rows.Add(new("rarity", TradeField.Rarity, "Rarity", null, rarity, "Optional rarity constraint.", true));
        var levels = item.Properties.Where(p => p.Label == "Item Level").ToArray();
        if (levels.Length == 1 && int.TryParse(levels[0].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int ilvl) && ilvl > 0)
            rows.Add(new("ilvl", TradeField.ItemLevel, "Item level", ilvl, null, "Optional minimum item level; defaults to the inspected item's actual level."));
        if (dps.Total is not null && dps.Warnings.Count == 0)
        {
            // Trade DPS is not necessarily raw clipboard DPS (quality and other mechanics can differ).
            // Do not assume chaos-inclusive total uses the same server definition.
            if (dps.Chaos == 0) AddDps("dps", TradeField.TotalDps, "Total DPS", dps.Total);
            AddDps("pdps", TradeField.PhysicalDps, "Physical DPS", dps.Physical);
            AddDps("edps", TradeField.ElementalDps, "Elemental DPS", dps.Elemental);
            AddDps("aps", TradeField.AttacksPerSecond, "Attacks per second", dps.AttacksPerSecond);
        }
        if (!EndgamePricing.IsEndgame(item) && mode is (TradeMode.Pseudo or TradeMode.Category) && pseudo is not null && pseudo.Warning is null)
        {
            foreach (var p in pseudo.Rows)
            {
                // Keep component totals for local calculations only. Trade offers one
                // interchangeable elemental sum and an independent chaos resistance.
                if (p.Id is "fire-res" or "cold-res" or "lightning-res" or "res-sum") continue;
                var row = new TradeFilterRow("pseudo:" + p.Id, TradeField.PseudoStat, p.Label, p.Value, null,
                    $"Local partial sum ({p.Scope}); not a native trade stat until reviewed. Sources: " + string.Join("; ", p.Contributions.Select(c => c.Line.Raw)))
                { SourceKeys = sources.Where(s => p.Contributions.Any(c => ReferenceEquals(c.Group, s.Group) && ReferenceEquals(c.Line, s.Line))).Select(s => s.Key).ToArray() };
                // Multi-line effects can restrict/negate an otherwise
                // unconditional stat. Do not feed one fragment into a pseudo.
                if (row.SourceKeys.Any(multiKeys.Contains)) continue;
                // No native rarity pseudo ID is present. Use the two official unconditional IDs.
                if (p.Id=="item-rarity" && catalog is not null && RarityAggregateIds.All(catalog.ContainsId))
                    row=row with { AggregateTradeIds=RarityAggregateIds,
                        Label="Item rarity sum",
                        Hint="Explicit + implicit unconditional item rarity. Uses a weighted trade group. If only one source matters, choose its normal modifier instead." };
                rows.Add(mappings?.Resolve(row, item, p, null, null) ?? row);
            }
        }
        if (EndgamePricing.IsTablet(item) && item.TabletUses is int uses)
            rows.Add(new("pseudo:tablet-uses", TradeField.PseudoStat, "Uses remaining", uses,
                null, "Minimum remaining uses on this tablet.", true));
        // Category limits the default selection, not the available modifiers.
        for (int g = 0; g < item.Modifiers.Count; g++)
        {
            var group = item.Modifiers[g];
            for (int l = 0; l < group.Lines.Count;)
            {
                string key = $"mod:{g}:{l}";
                int length = multi.GetValueOrDefault(key, 1);
                var parts = group.Lines.Skip(l).Take(length).ToArray();
                var line = parts[0];
                var keys = Enumerable.Range(l, length).Select(k => $"mod:{g}:{k}").ToArray();
                var text = length == 1 ? DisplayText(line) :
                    string.Join("\n", parts.Select(p => TradeStatCatalog.WithoutSourceTag(DisplayText(p))));
                decimal? actual = length == 1
                    ? SingleValue(line, TradeStatCatalog.WithoutSourceTag(text)) ?? DamageRangeAverage(line, TradeStatCatalog.WithoutSourceTag(text))
                    : null;
                if (parts.Any(p => TradeStatCatalog.IsUnscalable(p.Raw) || p.Rolls.Any(r => !r.IsWithinRange)))
                    actual = null;
                else if (catalog is not null)
                {
                    var matched = catalog.Candidates(text, CanonicalStatResolver.CandidateKind(group), group.Source, item)
                        .Where(s => IsSupportedStatId(s.Id, false)).ToArray();
                    if (matched.Length > 0)
                    {
                        var values = matched.Select(s => TradeStatCatalog.SingleTemplateValue(s, text)).Distinct().ToArray();
                        if (values.Length == 1 && values[0].HasValue) actual = values[0];
                        else if (matched.Any(s => TradeStatCatalog.SlotCount(s) != 2) ||
                            length != 1 || DamageRangeAverage(line, TradeStatCatalog.WithoutSourceTag(text)) is null)
                            actual = null; // literal or ambiguous/multi-value effect
                    }
                }
                var row = new TradeFilterRow(key, TradeField.ExactStat, text, actual, null,
                    $"{group.Kind} · {group.Source ?? "ordinary/unknown source"} · {group.Name ?? "unnamed"}\n" +
                    string.Join("\n", parts.Select(p => p.Raw)) +
                    "\nUnrecognized multi-value lines support presence only.") { SourceKeys = keys };
                if(length==1 && catalog!=null)
                {
                    foreach(var alternative in TradeStatOverrides.Default.Document.AlternativeStats)
                    {
                        if(TradeStatCatalog.Normalize(text)!=alternative.Template ||
                           alternative.BaseType!=null && alternative.BaseType!=item.BaseType ||
                           alternative.UniqueName!=null && !(group is {IsAdvanced:true,Kind:ModifierKind.Unique} &&
                               string.IsNullOrEmpty(group.Source) && UniqueInspectionSearch.IsEligible(item) && alternative.UniqueName==item.Name))continue;
                        var ids=catalog.Candidates(text,CanonicalStatResolver.CandidateKind(group),group.Source,item).Select(s=>s.Id);
                        if(alternative.Ids.ToHashSet(StringComparer.Ordinal).SetEquals(ids))
                            row=row with {Alternative=alternative};
                    }
                }
                rows.Add(length == 1 ? mappings?.Resolve(row, item, null, group, line) ?? row : row);
                l += length;
            }
        }
        return rows;
        void AddDps(string key, TradeField field, string label, decimal? value)
        {
            if (value is > 0) rows.Add(new TradeFilterRow(key, field, label, value, null,
                "Clipboard value; trade-site quality/weapon mechanics may differ. Verify the range in the browser.")
            { ElementalOptions = field == TradeField.ElementalDps ? ElementalDpsFilters.Options(dps, catalog) : [] });
        }
    }
    public static string DisplayText(ModifierLine line)
    {
        string text = line.Raw;
        var result = new StringBuilder(text.Length);
        int offset = 0;
        foreach (var roll in line.Rolls)
        {
            int at = text.IndexOf(roll.Raw, offset, StringComparison.Ordinal), paren = roll.Raw.IndexOf('(');
            while (at > 0 && (char.IsLetterOrDigit(text[at-1]) || text[at-1] == '.'))
                at = text.IndexOf(roll.Raw, at + 1, StringComparison.Ordinal);
            if (!roll.IsWithinRange || at < 0 || paren <= 0) return line.Raw;
            result.Append(text, offset, at - offset).Append(roll.Raw[..paren].TrimEnd());
            offset = at + roll.Raw.Length;
        }
        return result.Append(text, offset, text.Length - offset).ToString();
    }
    private static decimal? SingleValue(ModifierLine line, string text)
    {
        if (text.Contains('(') || text.Contains(')') || line.Rolls.Count > 1 || line.Rolls.Any(r => !r.IsWithinRange)) return null;
        var matches = Number.Matches(text);
        if (matches.Count != 1 || !decimal.TryParse(matches[0].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)) return null;
        if (line.Rolls.Count == 1 && line.Rolls[0].Actual != value) return null;
        return value;
    }
    // The trade site represents flat "Adds X to Y ... Damage" modifiers by
    // their average damage. Only this well-defined two-number pattern is
    // converted to a scalar; other multi-value modifiers remain presence-only.
    private static decimal? DamageRangeAverage(ModifierLine line, string text)
    {
        if (!text.StartsWith("Adds ", StringComparison.OrdinalIgnoreCase) ||
            !(text.EndsWith(" Damage", StringComparison.OrdinalIgnoreCase) || text.EndsWith(" Damage to Attacks", StringComparison.OrdinalIgnoreCase)) ||
            text.Contains('(') || text.Contains(')')) return null;
        var match = Regex.Match(text, @"\AAdds (?<low>\d+(?:\.\d+)?) to (?<high>\d+(?:\.\d+)?) (?:Physical|Fire|Cold|Lightning|Chaos) Damage(?: to Attacks)?\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (!match.Success ||
            !decimal.TryParse(match.Groups["low"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var low) ||
            !decimal.TryParse(match.Groups["high"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var high) ||
            high < low) return null;
        return (low + high) / 2m;
    }
    public static string SuggestedMinimum(TradeFilterRow row, int percent)
    {
        if (percent is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(percent));
        if (row.Key == "pseudo:tablet-uses") return row.Actual?.ToString(CultureInfo.InvariantCulture) ?? "";
        if (row.Actual is not { } value || value <= 0 || value > 1_000_000_000m) return "";
        // Exact levels, APS to two decimals, DPS to one; use the observed precision for stats.
        if (row.Field == TradeField.ItemLevel) return value.ToString(CultureInfo.InvariantCulture);
        if (value < 10 && row.IsStat) return value.ToString(CultureInfo.InvariantCulture);
        int digits = row.Field == TradeField.AttacksPerSecond ? 2 : row.IsStat ? Math.Min(2, (decimal.GetBits(value)[3] >> 16) & 255) : 1;
        decimal factor = digits == 2 ? 100m : digits == 1 ? 10m : 1m;
        return (decimal.Floor(value * percent / 100m * factor) / factor).ToString("0.##", CultureInfo.InvariantCulture);
    }
    public static bool IsSupportedStatId(string? id, bool pseudo) => id is { Length: > 0 and <= 128 } && StatId.IsMatch(id) && pseudo == id.StartsWith("pseudo.", StringComparison.Ordinal);
    // A user may explicitly deselect these rows. Never discard filters in Build.
    // Two explicit stats share the same template. Only the named ring search
    // can safely treat these as alternatives. Never sum their values.
    internal static bool HasAlternatives(TradeFilterRow row) =>
        row.Alternative is { } alternative && row.Field==TradeField.ExactStat && row.Mapping is null &&
        TradeStatCatalog.Normalize(row.Label)==alternative.Template;

    private static string[] RarityAggregateIds=>TradeStatOverrides.Default.Document.RarityAggregateIds;
    public static bool HasRarityAggregate(TradeFilterRow row) =>
        row.Field==TradeField.PseudoStat && row.Key=="pseudo:item-rarity" &&
        row.AggregateTradeIds.SequenceEqual(RarityAggregateIds,StringComparer.Ordinal);
    public static bool NeedsTradeId(TradeFilterChoice choice) =>
        choice.Selected && choice.Row.IsStat && choice.Row.Mapping is null && !HasRarityAggregate(choice.Row) && !HasAlternatives(choice.Row) &&
        !IsSupportedStatId(choice.TradeId.Trim(), choice.Row.Field == TradeField.PseudoStat);

    // Hybrid and pure affixes can contribute to one local stat. Only combine
    // selected, unweighted contributions with the same known additive ID.
    private static TradeFilterChoice[] CombineAdditiveStats(TradeFilterChoice[] selected)
    {
        var merged = new Dictionary<string, TradeFilterChoice>();
        var consumed = new HashSet<string>();
        foreach (var group in selected.GroupBy(c => c.TradeId.Trim(), StringComparer.Ordinal))
        {
            if(group.Count()<2||!TradeStatOverrides.Default.Document.AdditiveIds.Contains(group.Key,StringComparer.Ordinal))continue;
            if (group.Any(c => c.Row.Field != TradeField.ExactStat || c.Row.Mapping != null ||
                c.Row.Actual is not > 0)) continue;
            var parts = group.Select(c => Bounds(c.Minimum, c.Maximum, c.Row.Label)).ToArray();
            string Total(string key)
            {
                if (parts.All(b => !b.ContainsKey(key))) return "";
                if (parts.Any(b => !b.ContainsKey(key)))
                    throw new InvalidDataException(group.First().Row.Label + ": set " + key + " for all selected contributions or clear it for all.");
                return parts.Sum(b => b[key]).ToString(CultureInfo.InvariantCulture);
            }
            var first = group.First();
            var combined = first.Row with {
                Label = string.Join(" + ", group.Select(c => c.Row.Label)),
                Actual = group.Sum(c => c.Row.Actual),
                SourceKeys = group.SelectMany(c => c.Row.SourceKeys).ToArray()
            };
            merged[first.Row.Key] = first with { Row = combined, Minimum = Total("min"), Maximum = Total("max") };
            foreach (var other in group.Skip(1)) consumed.Add(other.Row.Key);
        }
        return selected.Where(c => !consumed.Contains(c.Row.Key)).Select(c => merged.GetValueOrDefault(c.Row.Key, c)).ToArray();
    }

    // Strength contributes 2 maximum Life per point by default. Selecting both
    // pseudo filters is intentional, not a conflicting source selection.
    private static bool IsDerivedStrengthLifePair(TradeFilterRow a, TradeFilterRow b) =>
        (a.Key == "pseudo:strength" && b.Key == "pseudo:life") ||
        (a.Key == "pseudo:life" && b.Key == "pseudo:strength");

    public static TradeLink Build(TradeDraft draft)
    {
        string league = Text(draft.League, "league", 100);
        if (!TradeLeagueOptions.IsValidName(league)) throw new InvalidDataException("Invalid league name.");
        if (draft.Status is not ("available" or "securable" or "online" or "any")) throw new InvalidDataException("Invalid listing status.");
        if (draft.Corrupted is not ("any" or "true" or "false")) throw new InvalidDataException("Invalid corruption filter.");
        var selected = draft.Choices.Where(c => c.Selected).ToArray();
        if (selected.Length + draft.Extra.Count > 72) throw new InvalidDataException("Too many filters.");
        if (selected.Select(c => c.Row.Key).Distinct(StringComparer.Ordinal).Count() != selected.Length) throw new InvalidDataException("Duplicate filter row.");
        selected = CombineAdditiveStats(selected);
        if(draft.CountGroup!=null)selected=selected.OrderBy(c=>c.Row.Field==TradeField.PseudoStat).ToArray();
        var query = new Dictionary<string, object> { ["status"] = new { option = draft.Status } };
        var summary = new List<string> { $"League: {league}", $"Listing status: {draft.Status}", $"Corrupted: {draft.Corrupted}" };
        var groups = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
        var warnings = new List<string>();
        var statRows = selected.Where(c => c.Row.IsStat).Select(c => c.Row).ToArray();
        if (statRows.Length > 6) warnings.Add("Many stat filters: the trade site may reject complex searches or exclude comparable items.");
        for (int i = 0; i < statRows.Length; i++)
            for (int j = i + 1; j < statRows.Length; j++)
                if (!IsDerivedStrengthLifePair(statRows[i], statRows[j]) &&
                    !(statRows[i].Key is "pseudo:ele-res-sum" or "pseudo:chaos-res" &&
                      statRows[j].Key is "pseudo:ele-res-sum" or "pseudo:chaos-res") &&
                    statRows[i].SourceKeys.Intersect(statRows[j].SourceKeys, StringComparer.Ordinal).Any())
                    warnings.Add($"Overlapping contributions: {statRows[i].Label} / {statRows[j].Label}. Both filters constrain the search.");
        var aggregateGroups = new List<object>();
        var stats = new List<object>(); var ids = new HashSet<string>(StringComparer.Ordinal);
        var excludedIds = new HashSet<string>(StringComparer.Ordinal);
        if (draft.Corrupted != "any") Set("misc_filters", "corrupted", new { option = draft.Corrupted });
        foreach (var choice in selected)
        {
            var row = choice.Row;
            if (choice.ElementalScope != ElementalDpsScope.Any && row.Field != TradeField.ElementalDps)
                throw new InvalidDataException("Elemental scope only applies to elemental DPS.");
            if (row.IsOption)
            {
                string option = Text(choice.Option, row.Label, 180);
                if (row.Field == TradeField.Category)
                {
                    var category = TradeCategories.ForId(option);
                    if (category is null || option != row.Option) throw new InvalidDataException("Unsupported or changed item category.");
                    Set("type_filters", "category", new { option });
                    summary.Add("Category: " + category.Label);
                    continue;
                }
                if (row.Field == TradeField.Rarity)
                {
                    if (!Rarities.Contains(option, StringComparer.Ordinal)) throw new InvalidDataException("Unsupported rarity.");
                    Set("type_filters", "rarity", new { option });
                }
                else if (!query.TryAdd(row.Field == TradeField.BaseType ? "type" : "name", option)) throw new InvalidDataException("Duplicate item identity filter.");
                summary.Add(row.Label + ": " + option);
                continue;
            }
            var bounds = Bounds(choice.Minimum, choice.Maximum, row.Label);
            if (bounds.Count > 0 && !row.IsNumeric) throw new InvalidDataException(row.Label + ": only presence is supported for this stat.");
            if (HasAlternatives(row))
            {
                var mapping=row.Alternative!;
                if (mapping.UniqueName!=null && !selected.Any(c => c.Row.Field == TradeField.UniqueName && c.Option == mapping.UniqueName))
                    throw new InvalidDataException("Keep the matching unique name selected for this comparison.");
                if (choice.TradeId.Length != 0 || mapping.Ids.Any(id => !ids.Add(id)) || ids.Count > 12)
                    throw new InvalidDataException("Conflicting alternative filter or more than 12 stat filters.");
                var alternatives = mapping.Ids.Select(id => bounds.Count == 0
                    ? (object)new { id, disabled = false } : new { id, disabled = false, value = bounds }).ToArray();
                aggregateGroups.Add(new { type = "count", value = new { min = 1 }, filters = alternatives });
                summary.Add(row.Label + " (any equivalent stat): " + Describe(bounds));
                continue;
            }
            if (HasRarityAggregate(row))
            {
                if(bounds.Count==0 || row.Mapping is not null)
                    throw new InvalidDataException("Item rarity sum requires its own minimum or maximum.");
                if(row.AggregateTradeIds.Any(id=>!ids.Add(id)) || ids.Count>12)
                    throw new InvalidDataException("Item rarity overlaps another rarity stat. Select the pseudo or individual rarity mods, not both.");
                aggregateGroups.Add(new { type="weight",value=bounds,filters=row.AggregateTradeIds.Select(id=>new {id,disabled=false,value=new {weight=1m}}).ToArray() });
                summary.Add(row.Label+": "+Describe(bounds));
                continue;
            }
            if (row.IsStat)
            {
                string id = choice.TradeId.Trim();
                if (row.Mapping is { } mapping)
                {
                    if (!mapping.Leagues.Contains(league, StringComparer.Ordinal)) throw new InvalidDataException(row.Label + ": mapping not reviewed for this league.");
                    if (id.Length != 0 && id != mapping.Id) throw new InvalidDataException(row.Label + ": the mapped modifier cannot be changed.");
                    id = mapping.Id;
                    bounds = CanonicalStatResolver.ToCanonicalBounds(row,id,bounds);
                    if (bounds.Values.Any(v => v is < -1_000_000_000m or > 1_000_000_000m))
                        throw new InvalidDataException(row.Label + ": scaled bound exceeds limit.");
                }
                if (row.Mapping is null)
                    bounds = CanonicalStatResolver.ToCanonicalBounds(row,id,bounds);
                if (!IsSupportedStatId(id, row.Field == TradeField.PseudoStat))
                    throw new InvalidDataException(row.Label + ": modifier unavailable. Deselect this filter to continue.");
                if(row.Key=="exclude-ammo" && id=="implicit.stat_3663551379")
                {
                    excludedIds.Add(id);
                    summary.Add("Exclude crossbows unable to fire");
                    continue;
                }
                if (!ids.Add(id)) throw new InvalidDataException("Duplicate modifier: " + row.Label + ". Combine the contributions explicitly or select a pseudo filter.");
                if (ids.Count > 12) throw new InvalidDataException("Select at most 12 stat filters in this prototype.");
                stats.Add(bounds.Count == 0 && draft.CountGroup!=null ? (object)new {id} : bounds.Count == 0 ? new { id, disabled = false } : (object)new { id, value = bounds, disabled = false });
                summary.Add(row.Label + ": " + Describe(bounds) + (row.Mapping is { } mapped ? $" (trade units; {mapped.Revision}; factor {mapped.Factor.ToString(CultureInfo.InvariantCulture)})" : ""));
            }
            else
            {
                if (bounds.Count == 0) throw new InvalidDataException(row.Label + ": enter a minimum or maximum, or deselect.");
                if (bounds.Values.Any(v => v < 0)) throw new InvalidDataException(row.Label + ": negative property bound.");
                if (row.Field == TradeField.ItemLevel && bounds.Values.Any(v => decimal.Truncate(v) != v)) throw new InvalidDataException("Item level must be an integer.");
                var (group, field) = row.Field switch
                {
                    TradeField.ItemLevel => ("type_filters", "ilvl"),
                    TradeField.TotalDps => ("equipment_filters", "dps"),
                    TradeField.PhysicalDps => ("equipment_filters", "pdps"),
                    TradeField.ElementalDps => ("equipment_filters", "edps"),
                    TradeField.AttacksPerSecond => ("equipment_filters", "aps"),
                    _ => throw new InvalidDataException("Unsupported filter field.")
                };
                if (row.Field == TradeField.ElementalDps && choice.ElementalScope != ElementalDpsScope.Any)
                {
                    var option = row.ElementalOptions.SingleOrDefault(o => o.Scope == choice.ElementalScope);
                    if (option is null || option.Dps <= 0 || !ElementalDpsFilters.ValidExclusions(option.Scope, option.ExcludeIds))
                        throw new InvalidDataException("Selected element is not supported by this item and catalog.");
                    excludedIds.UnionWith(option.ExcludeIds);
                    summary.Add($"Elemental DPS: {option.Scope} comparison; excludes other elements' flat-damage modifiers.");
                }
                Set(group, field, bounds); summary.Add(row.Label + ": " + Describe(bounds));
            }
        }
        foreach (var extra in draft.Extra)
        {
            var field = TradeOptions.Fields.Concat(TradeOptions.TemplateFields).SingleOrDefault(f=>f.Key==extra.Key)
                ?? throw new InvalidDataException("Unknown website filter.");
            var bounds = Bounds(extra.Min,extra.Max,field.Label);
            string opt = extra.Option.Trim();
            object value;
            if (field.Key=="account")
            {
                if(bounds.Count>0) throw new InvalidDataException("Invalid seller bounds.");
                value=new { input=Text(opt,"seller",64) };
            }
            else if (field.Options!=null && field.Key!="price")
            {
                if(bounds.Count>0 || !field.Options.Contains(opt)) throw new InvalidDataException("Invalid option for "+field.Label);
                value=new {option=opt};
            }
            else
            {
                if (bounds.Values.Any(n=>n<0 || (field.Whole && n!=decimal.Truncate(n))))
                    throw new InvalidDataException("Invalid range for "+field.Label);
                var range = bounds.ToDictionary(x=>x.Key,x=>(object)x.Value);
                if(opt.Length>0)
                {
                    if(field.Key!="price" || field.Options?.Contains(opt)!=true) throw new InvalidDataException("Invalid currency.");
                    range["option"]=opt;
                }
                if(range.Count==0) throw new InvalidDataException(field.Label+": enter a value or disable.");
                value=range;
            }
            string key=field.Key;
            if(TradeOptions.TemplateFields.Contains(field))
            {
                if(!draft.TemplateKeys.TryGetValue(field.Key,out var boundKey) || !AllowedTemplateKey(field,boundKey))
                    throw new InvalidDataException(field.Label+": missing browser field reference.");
                key=boundKey;
            }
            Set(field.Section+"_filters",key,value);
            summary.Add(field.Label+" · "+opt+(bounds.Count==0?"":" "+Describe(bounds)));
        }
        if (selected.Length == 0 && draft.Extra.Count==0 && draft.Corrupted == "any" && draft.CountGroup is null) throw new InvalidDataException("Select at least one filter.");
        // Browser deep links encode the QUERY itself, not the API POST {query,sort} envelope.
        var statGroups = new List<object>(aggregateGroups);
        if(stats.Count!=0 || (excludedIds.Count==0 && aggregateGroups.Count==0)) statGroups.Add(new { type="and", filters=stats });
        if(draft.CountGroup is {} count)
        {
            if(count.Ids.Length==0) throw new InvalidDataException("Cannot resolve tablet count modifiers. Check the stat catalogue or disable the group.");
            if(count.Minimum<1 || count.Minimum>count.Ids.Length || count.Ids.Length+ids.Count>12 ||
                count.Ids.Distinct().Count()!=count.Ids.Length || count.Ids.Any(id=>
                    count.Ranges.TryGetValue(id,out var choice)
                        ? choice.TradeId!=id || !IsSupportedStatId(id,choice.Row.Field==TradeField.PseudoStat)
                        : !Regex.IsMatch(id,@"^explicit[.]stat_[0-9]+$")))
                throw new InvalidDataException("Invalid modifier group or too many selected stats.");
            if(count.Ranges.Count>0 && count.Ids.Any(ids.Contains))
                throw new InvalidDataException("A counted modifier is already required by this rule.");
            object CountFilter(string id)
            {
                if(!count.Ranges.TryGetValue(id,out var range))return new {id};
                var bounds=Bounds(range.Minimum,range.Maximum,"Counted modifier");
                bounds=CanonicalStatResolver.ToCanonicalBounds(range.Row,id,bounds);
                return bounds.Count==0 ? new {id} : new {id,value=bounds};
            }
            statGroups.Add(new { type="count", value=new { min=count.Minimum }, filters=count.Ids.Select(CountFilter).ToArray() });
            summary.Add($"At least {count.Minimum} of {count.Ids.Length} modifiers");
        }
        if (excludedIds.Count > 0)
        {
            if (excludedIds.Overlaps(ids))
                throw new InvalidDataException("Elemental DPS selection excludes an active damage modifier. Deselect that modifier or choose Any.");
            // NOT means none of the other elements' flat-damage modifiers may
            // match. eDPS remains an aggregate equipment bound, not a fake stat ID.
            statGroups.Add(new { type = "not", filters = excludedIds.OrderBy(id => id, StringComparer.Ordinal).Select(id => new { id }) });
        }
        query["stats"] = statGroups;
        if (groups.Count > 0) query["filters"] = groups.ToDictionary(g => g.Key, g => new { filters = g.Value });
        string json = JsonSerializer.Serialize(query);
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Optimal, true)) gzip.Write(Encoding.UTF8.GetBytes(json));
        string blob = Convert.ToBase64String(buffer.ToArray()).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        string url = Site + Uri.EscapeDataString(league) + "/" + blob;
        if (url.Length > 6000) throw new InvalidDataException("Search link is too long; reduce filters.");
        return new(url, json, summary) { Warnings = warnings };
        void Set(string group, string field, object value)
        {
            if (!groups.TryGetValue(group, out var fields)) groups.Add(group, fields = new(StringComparer.Ordinal));
            if (!fields.TryAdd(field, value)) throw new InvalidDataException("Duplicate property filter: " + field);
        }
    }
    // Inspect only a user-provided compressed website link, never resolve a server search ID.
    internal static JsonElement ReadLinkQuery(string link)
    {
        if (link.Length > 12000 || !Uri.TryCreate(link.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0)
            throw new InvalidDataException("Paste a valid official compressed trade link.");
        string prefix = uri.Host switch
        {
            "pathofexile2.com" => "/trade/search/poe2/",
            "www.pathofexile.com" => "/trade2/search/poe2/",
            _ => throw new InvalidDataException("Not an official PoE 2 trade link.")
        };
        if (!uri.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal)) throw new InvalidDataException("Not a PoE 2 search link.");
        var segments = uri.AbsolutePath[prefix.Length..].Split('/');
        if (segments.Length != 2 || !segments[1].StartsWith("H4sI", StringComparison.Ordinal))
            throw new InvalidDataException("This is not a self-contained compressed link. Short search IDs cannot be resolved offline.");
        try
        {
            var blob = segments[1].Replace('-', '+').Replace('_', '/');
            blob += new string('=', (4 - blob.Length % 4) % 4);
            using var compressed = new MemoryStream(Convert.FromBase64String(blob));
            using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
            using var bytes = new MemoryStream();
            byte[] chunk = new byte[4096]; int n;
            while ((n = gzip.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (bytes.Length + n > 128 * 1024) throw new InvalidDataException("Trade link exceeds the local decoding limit.");
                bytes.Write(chunk, 0, n);
            }
            using var doc = JsonDocument.Parse(bytes.ToArray());
            var query = doc.RootElement;
            if (query.TryGetProperty("query", out var nested)) query = nested;
            if(query.ValueKind!=JsonValueKind.Object) throw new InvalidDataException("Missing query.");
            return query.Clone();
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException or KeyNotFoundException or IOException)
        { throw new InvalidDataException("Invalid or oversized compressed trade link.", ex); }
    }

    private static bool AllowedTemplateKey(SiteField field,string key) =>
        !string.IsNullOrEmpty(key) && Regex.IsMatch(key, @"\A[a-z][a-z0-9_]{0,62}\z") &&
        key is not ("corrupted" or "constructor" or "prototype") &&
        !TradeOptions.Fields.Any(x=>x.Section==field.Section && x.Key==key);

    public static string ReadTemplateKey(string link,SiteField field,string league)
    {
        if(!TradeOptions.TemplateFields.Contains(field)) throw new InvalidDataException("Unsupported template.");
        var query=ReadLinkQuery(link);
        var uri=new Uri(link.Trim());
        if(Uri.UnescapeDataString(uri.Segments[^2].TrimEnd('/'))!=league)
            throw new InvalidDataException("Use a reference link from the current league.");
        if(query.TryGetProperty("filters",out var filters) && filters.ValueKind==JsonValueKind.Object &&
           filters.TryGetProperty(field.Section+"_filters",out var section) && section.ValueKind==JsonValueKind.Object &&
           section.TryGetProperty("filters",out var values) && values.ValueKind==JsonValueKind.Object)
        {
            var fields=values.EnumerateObject().ToArray();
            if(fields.Length==1 && AllowedTemplateKey(field,fields[0].Name) && fields[0].Value.ValueKind==JsonValueKind.Object)
            {
                var parts=fields[0].Value.EnumerateObject().ToArray();
                if(parts.Length>0 && (field.Options==null
                    ? parts.All(x=>x.Name is "min" or "max" && x.Value.ValueKind==JsonValueKind.Number)
                    : parts.Length==1 && parts[0].Name=="option" && parts[0].Value.ValueKind==JsonValueKind.String &&
                       parts[0].Value.GetString() is "true" or "false"))
                    return fields[0].Name;
            }
        }
        throw new InvalidDataException("Use a compressed link with only "+field.Label+" enabled in its section.");
    }

    public static IReadOnlyList<string> ReadLinkStatIds(string link)
    {
        var query=ReadLinkQuery(link);
        try
        {
            if (!query.TryGetProperty("stats", out var stats)) return [];
            var result = new List<string>();
            foreach (var group in stats.EnumerateArray())
                foreach (var filter in group.GetProperty("filters").EnumerateArray())
                    if (filter.TryGetProperty("id", out var idElement) && idElement.GetString() is { } id && id.Length <= 128 && StatId.IsMatch(id))
                        result.Add(id);
            return result.Distinct(StringComparer.Ordinal).ToArray();
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidOperationException or KeyNotFoundException or IOException)
        { throw new InvalidDataException("Invalid or oversized compressed trade link.", ex); }
    }
    private static string Text(string? value, string name, int maximum)
    {
        string result = value?.Trim() ?? "";
        if (result.Length == 0 || result.Length > maximum || result.Any(char.IsControl)) throw new InvalidDataException("Enter a valid " + name + ".");
        return result;
    }
    private static Dictionary<string, decimal> Bounds(string min, string max, string label)
    {
        var result = new Dictionary<string, decimal>();
        Add("min", min); Add("max", max);
        if (result.TryGetValue("min", out var a) && result.TryGetValue("max", out var b) && a > b) throw new InvalidDataException(label + ": minimum exceeds maximum.");
        return result;
        void Add(string key, string text)
        {
            text = text.Trim(); if (text.Length == 0) return;
            // Accept German decimal commas as well as dots, not thousands separators.
            if (text.Contains(',') && text.Contains('.')) throw new InvalidDataException(label + ": ambiguous number.");
            if (!decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) || value is < -1_000_000_000m or > 1_000_000_000m)
                throw new InvalidDataException(label + ": invalid " + key + " value.");
            result.Add(key, value);
        }
    }
    private static string Describe(Dictionary<string, decimal> bounds) => bounds.Count == 0 ? "presence only" : string.Join(" / ", bounds.Select(b => b.Key + " " + b.Value.ToString(CultureInfo.InvariantCulture)));
}
